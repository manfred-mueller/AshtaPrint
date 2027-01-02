using System.Collections.Concurrent;
using System.Diagnostics;
using AshtaPrint.Kern;

namespace AshtaCam.Kern;

/// <summary>Kennt alle Kameras und ihren Zustand, schaltet sie und hält die Livebilder bereit.</summary>
public sealed class Zentrale(Ablage ablage, ISchutz schutz, string go2rtc, Action<Process>? gestartet = null) : IAsyncDisposable
{
    /// <summary>Takt der Abfrage. In Tests kürzer.</summary>
    public TimeSpan Takt { get; init; } = TimeSpan.FromSeconds(15);
    /// <summary>So lange gilt eine geschaltete Stellung, bevor wieder die Kamera gefragt wird. Sie schreibt ihre Werte verzögert.</summary>
    public TimeSpan Nachlauf { get; init; } = TimeSpan.FromSeconds(8);
    public TimeSpan NeustartMindestens { get; init; } = TimeSpan.FromSeconds(15);
    /// <summary>Für Kameras, deren Bild in AshtaPrint schon zugeschnitten ist.</summary>
    public AusAshtaPrint? AshtaPrint { get; init; }
    private static readonly TimeSpan NeustartHoechstens = TimeSpan.FromMinutes(4);

    private sealed class Zustand
    {
        public readonly SemaphoreSlim Dran = new(1, 1);
        public readonly ConcurrentDictionary<string, (string Wert, DateTime Bis)> Gesetzt = new();
        public volatile IReadOnlyDictionary<string, string>? Werte, Status;
        public DateTime StatusVon;
        public bool? Erreichbar;
        public string Fehler = "";
        public DateTime? NeustartSeit;
        public int Aussetzer;
        /// <summary>Warum eine Kamera, die nach yi-hack aussieht, sich noch nicht steuern lässt.</summary>
        public string YiGrund = "";
        public DateTime YiErneut;
    }

    /// <summary>Schalter der Oberfläche: Befehl für camera_settings.sh, Feld in camera.conf und erlaubte Werte.</summary>
    private static readonly Dictionary<string, (string Befehl, string Feld, string[] Werte)> Schalter = new()
    {
        ["an"] = ("switch_on", "SWITCH_ON", ["yes", "no"]),
        ["ir"] = ("ir", "IR", ["yes", "no"]),
        ["led"] = ("led", "LED", ["yes", "no"]),
        ["dreh"] = ("rotate", "ROTATE", ["yes", "no"]),
        ["bewegt"] = ("save_video_on_motion", "SAVE_VIDEO_ON_MOTION", ["yes", "no"]),
        ["ger"] = ("sound_detection", "SOUND_DETECTION", ["yes", "no"]),
        ["baby"] = ("baby_crying_detect", "BABY_CRYING_DETECT", ["yes", "no"]),
        ["stufe"] = ("sensitivity", "SENSITIVITY", ["low", "medium", "high"]),
    };

    private readonly ConcurrentDictionary<string, Zustand> _z = new();
    private readonly CancellationTokenSource _ende = new();
    private readonly SemaphoreSlim _serverDran = new(1, 1);
    private Livebildserver? _server;
    private string _serverFuer = "", _serverFehler = "";
    private DateTime _serverVersuch;
    private Task? _schleife;
    private long _gefragt;
    private ConcurrentDictionary<string, string> _ergebnisse = new();
    private volatile bool _richtetEin;

    private Zustand Z(string id) => _z.GetOrAdd(id, _ => new());
    private Kamera Finden(string id) => ablage.Liste().FirstOrDefault(k => k.Id == id) ?? throw new Meldung("Diese Kamera gibt es nicht mehr.");

    private Zugang Zugang(Kamera k) => new(k.Benutzer, k.PasswortGeschuetzt.Length == 0 ? "" : schutz.Oeffnen(k.PasswortGeschuetzt)
        ?? throw new Meldung("Das Passwort lässt sich nicht lesen. Trag es unter „Bearbeiten“ neu ein."));
    private string Schuetzen(string p) => p.Length == 0 ? "" : schutz.Schuetzen(p);

    // ---- Zustand ------------------------------------------------------------------------------------------------

    /// <summary>Alles, was die Oberfläche zeigt. Solange sie fragt, werden die Kameras im Hintergrund abgefragt.</summary>
    public async Task<object> ZustandAsync()
    {
        Interlocked.Exchange(ref _gefragt, Environment.TickCount64);
        _schleife ??= Task.Run(SchleifeAsync);
        BilderUebernehmen();
        var liste = ablage.Liste();
        await ServerAsync(liste);
        return new
        {
            kameras = liste.Select(Ansicht).ToList(),
            video = _server?.Adresse ?? "", videoFehler = _serverFehler,
            version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "",
            lauf = new { aktiv = _richtetEin, ergebnisse = new Dictionary<string, string>(_ergebnisse) },
        };
    }

    private object Ansicht(Kamera k)
    {
        var z = Z(k.Id);
        string? Wert(string was)
        {
            if (z.Gesetzt.TryGetValue(was, out var g) && g.Bis > DateTime.UtcNow) return g.Wert;
            return z.Werte?.GetValueOrDefault(Schalter[was].Feld);
        }
        var s = z.Status;
        return new
        {
            id = k.Id, name = k.Name, art = k.Art.ToString(), adresse = k.Adresse, drehung = k.Drehung & 3, zuschnitt = k.Zuschnitt, verdeckt = k.Verdeckt, benutzer = k.Benutzer, zugangNeu = k.BenutzerNeu.Length > 0,
            lage = z.NeustartSeit is not null ? "neustart" : z.Erreichbar switch { true => "da", false => "weg", null => k.Art == Art.usb ? "da" : "offen" },
            fehler = z.Fehler, yiGrund = k.Art == Art.netz ? z.YiGrund : "",
            werte = k.Art == Art.yi && z.Werte is not null ? Schalter.Keys.ToDictionary(w => w, Wert) : null,
            status = s is null ? null : new { version = s.GetValueOrDefault("fw_version"), wlan = s.GetValueOrDefault("wlan_strength"), sd = s.GetValueOrDefault("free_sd"), laeuft = s.GetValueOrDefault("uptime") },
        };
    }

    private async Task SchleifeAsync()
    {
        while (!_ende.IsCancellationRequested)
        {
            try
            {
                // Sieht niemand hin, bleiben die Kameras in Ruhe.
                if (Environment.TickCount64 - Interlocked.Read(ref _gefragt) < 10_000)
                    await Parallel.ForEachAsync(ablage.Liste(), new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = _ende.Token }, async (k, ct) => await AbfragenAsync(k, ct));
                // Eine startende Kamera soll bald wieder auftauchen, eine neue gleich erscheinen.
                for (var bis = DateTime.UtcNow + Takt; DateTime.UtcNow < bis;)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(500, Takt.TotalMilliseconds)), _ende.Token);
                    if (ablage.Liste().Any(k => k.Art != Art.usb && Z(k.Id) is { Erreichbar: null, NeustartSeit: null })) break;
                }
            }
            catch (OperationCanceledException) when (_ende.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                // Die Abfrage darf nie ganz aufhören, etwa wenn die Kameraliste gerade gesperrt ist.
                Trace.TraceError(ex.ToString());
                try { await Task.Delay(2000, _ende.Token); } catch (OperationCanceledException) { return; }
            }
        }
    }

    private async Task AbfragenAsync(Kamera k, CancellationToken ct)
    {
        if (k.Art == Art.usb) return;
        var z = Z(k.Id);
        if (z.NeustartSeit is { } seit && DateTime.UtcNow - seit < NeustartMindestens) return;
        if (!await z.Dran.WaitAsync(0, ct)) return;   // wird gerade geschaltet
        try
        {
            if (k.Art == Art.netz)
            {
                var u = new Uri(k.Adresse);
                int port = u.Port > 0 ? u.Port : u.Scheme == "rtsps" ? 322 : 554;
                bool da = await Suche.OffenAsync(u.Host, port, 4000, ct);
                Melden(z, da ? "" : "nicht erreichbar");
                if (da && DateTime.UtcNow >= z.YiErneut && SiehtNachYiAus(u)) await UmstellenAsync(k, u, z, ct);
                return;
            }
            z.Werte = await MitZugangAsync(k, x => YiHack.KonfigAsync(k.Adresse, "camera", x, ct));
            if (DateTime.UtcNow - z.StatusVon > TimeSpan.FromMinutes(1) || z.NeustartSeit is not null || z.Erreichbar != true)
            {
                z.Status = await MitZugangAsync(k, x => YiHack.StatusAsync(k.Adresse, x, ct));
                z.StatusVon = DateTime.UtcNow;
            }
            z.NeustartSeit = null;
            Melden(z, "");
        }
        catch (AnmeldungNoetig ex) { z.NeustartSeit = null; z.Aussetzer = 9; Melden(z, ex.Message); }
        catch (Meldung ex) { Melden(z, ex.Message); }
        finally { z.Dran.Release(); }
    }

    private static bool SiehtNachYiAus(Uri livebild) => livebild.Scheme == "rtsp" && livebild.AbsolutePath is "/ch0_0.h264" or "/ch0_1.h264";

    /// <summary>Eine nur zum Ansehen eingetragene Kamera bekommt die volle Steuerung, sobald dort yi-hack antwortet. Name und Zugang bleiben.</summary>
    private async Task UmstellenAsync(Kamera k, Uri livebild, Zustand z, CancellationToken ct)
    {
        z.YiErneut = DateTime.UtcNow + TimeSpan.FromMinutes(1);
        try
        {
            var x = Zugang(k);
            var status = await YiHack.StatusAsync(livebild.Host, x, ct);
            if (!YiHack.IstYiHack(status)) { z.YiErneut = DateTime.MaxValue; z.YiGrund = ""; return; }
            var werte = await YiHack.KonfigAsync(livebild.Host, "camera", x, ct);
            // Gleich übernehmen, sonst blieben die Schalter bis zur nächsten Abfrage grau.
            (z.Status, z.StatusVon, z.Werte) = (status, DateTime.UtcNow, werte);
            ablage.Aendern(l => l.Any(a => a.Id != k.Id && a.Art == Art.yi && a.Adresse == livebild.Host) ? l
                : l.Select(a => a.Id == k.Id && a.Art == Art.netz ? a with { Art = Art.yi, Adresse = livebild.Host, AdresseKlein = "", RtspPort = livebild.Port > 0 ? livebild.Port : 554 } : a));
            z.YiGrund = "";
        }
        catch (Meldung ex) { z.YiGrund = ex.Message; }
    }

    private static void Melden(Zustand z, string fehler)
    {
        if (fehler.Length == 0) { (z.Erreichbar, z.Fehler, z.Aussetzer) = (true, "", 0); return; }
        if (z.NeustartSeit is { } s)
        {
            if (DateTime.UtcNow - s < NeustartHoechstens) return;
            z.NeustartSeit = null;
        }
        else if (z.Erreichbar == true && ++z.Aussetzer < 2) { z.Fehler = fehler; return; }   // ein einzelner Aussetzer im WLAN zählt noch nicht
        (z.Erreichbar, z.Fehler) = (false, fehler);
    }

    /// <summary>Nach dem gemeinsamen Einrichten gilt ein neuer Zugang erst ab dem Neustart. Bis dahin passt der alte.</summary>
    private async Task<T> MitZugangAsync<T>(Kamera k, Func<Zugang, Task<T>> was)
    {
        try { return await was(Zugang(k)); }
        catch (AnmeldungNoetig) when (k.BenutzerNeu.Length > 0)
        {
            var neu = new Zugang(k.BenutzerNeu, schutz.Oeffnen(k.PasswortNeuGeschuetzt) ?? throw new Meldung("Das Passwort lässt sich nicht lesen. Trag es unter „Bearbeiten“ neu ein."));
            var t = await was(neu);
            // k kann schon veraltet sein: nur übernehmen, was noch aussteht, sonst wäre der Zugang beim zweiten Mal leer.
            ablage.Ersetzen(k.Id, x => x.BenutzerNeu.Length == 0 || x.PasswortNeuGeschuetzt != k.PasswortNeuGeschuetzt ? x
                : x with { Benutzer = x.BenutzerNeu, PasswortGeschuetzt = x.PasswortNeuGeschuetzt, BenutzerNeu = "", PasswortNeuGeschuetzt = "" });
            return t;
        }
    }

    // ---- Livebilder ---------------------------------------------------------------------------------------------

    private async Task ServerAsync(IReadOnlyList<Kamera> liste)
    {
        if (!await _serverDran.WaitAsync(0)) return;
        try
        {
            var bilder = new Dictionary<string, string[]>();
            foreach (var k in liste.Where(k => k.Art != Art.usb))
            {
                Zugang z;
                try { z = Zugang(k); } catch (Meldung) { continue; }
                string gross, klein;
                if (k.Art == Art.yi) { var b = $"rtsp://{k.Adresse.Split(':')[0]}:{k.RtspPort}/ch0_"; (gross, klein) = (b + "0.h264", b + "1.h264"); }
                else (gross, klein) = (k.Adresse, k.AdresseKlein);
                // Jeweils mit dem anderen Bild als Ersatz: Ab Werk sendet yi-hack nur das große.
                string[] beide = [.. new[] { gross, klein }.Where(a => a.Length > 0).Select(a => Adressen.MitZugang(a, z))];
                bilder[k.Id] = beide;
                bilder[k.Id + "_klein"] = [.. beide.Reverse()];
            }
            var fuer = string.Join("\n", bilder.Select(b => b.Key + " " + string.Join(" ", b.Value)));
            if (_server is { Laeuft: true } && fuer == _serverFuer) return;
            if (_serverFehler.Length > 0 && fuer == _serverFuer && DateTime.UtcNow - _serverVersuch < TimeSpan.FromSeconds(20)) return;
            _server?.Dispose();
            _server = null;
            (_serverFuer, _serverVersuch, _serverFehler) = (fuer, DateTime.UtcNow, "");
            if (bilder.Count == 0) return;
            try { _server = await Livebildserver.StartenAsync(go2rtc, bilder, gestartet, _ende.Token); }
            catch (Exception ex) when (ex is Meldung or IOException or UnauthorizedAccessException) { _serverFehler = ex.Message; }
        }
        finally { _serverDran.Release(); }
    }

    // ---- Schalten und Einrichten --------------------------------------------------------------------------------

    /// <summary>Schaltet mehrere Kameras und gibt die zurück, bei denen es nicht geklappt hat.</summary>
    public Task<Dictionary<string, string>> SchaltenAsync(IEnumerable<string> ids, string was, string wert) => JeKameraAsync(ids, 12, async (k, z) =>
    {
        if (!Schalter.TryGetValue(was, out var s) || !s.Werte.Contains(wert)) throw new Meldung("Unbekannter Schalter.");
        // Gleich anzeigen, sonst wirkt der Knopf träge. Geht es schief, gilt wieder die Stellung der Kamera.
        z.Gesetzt[was] = (wert, DateTime.UtcNow + TimeSpan.FromSeconds(30));
        try
        {
            await MitZugangAsync(k, async x => { await YiHack.SchaltenAsync(k.Adresse, s.Befehl, wert, x, _ende.Token); return true; });
            z.Gesetzt[was] = (wert, DateTime.UtcNow + Nachlauf);
        }
        catch { z.Gesetzt.TryRemove(was, out _); throw; }
    });

    public Task<Dictionary<string, string>> NeustartAsync(IEnumerable<string> ids) => JeKameraAsync(ids, 8, NeuStartenAsync);

    private async Task NeuStartenAsync(Kamera k, Zustand z)
    {
        await MitZugangAsync(k, async x => { await YiHack.NeustartAsync(k.Adresse, x, _ende.Token); return true; });
        z.NeustartSeit = DateTime.UtcNow;
    }

    private async Task<Dictionary<string, string>> JeKameraAsync(IEnumerable<string> ids, int zugleich, Func<Kamera, Zustand, Task> was)
    {
        var fehler = new ConcurrentDictionary<string, string>();
        await Parallel.ForEachAsync(ids.Distinct(), new ParallelOptions { MaxDegreeOfParallelism = zugleich, CancellationToken = _ende.Token }, async (id, ct) =>
        {
            var z = Z(id);
            await z.Dran.WaitAsync(ct);
            try
            {
                var k = Finden(id);
                if (k.Art != Art.yi) throw new Meldung("Diese Kamera zeigt AshtaCam nur an.");
                if (z.NeustartSeit is not null) throw new Meldung("startet gerade neu");
                await was(k, z);
            }
            catch (Meldung ex) { fehler[id] = ex.Message; }
            finally { z.Dran.Release(); }
        });
        return new(fehler);
    }

    /// <summary>Läuft im Hintergrund weiter, der Fortschritt steht in <see cref="ZustandAsync"/>.</summary>
    public Task EinrichtenAsync(IReadOnlyList<string> ids, Einrichtung was, bool neustart)
    {
        var werte = was.Werte();   // prüft die Eingaben, bevor irgendetwas losgeht
        if (ids.Count == 0) throw new Meldung("Es ist keine Kamera gewählt.");
        lock (_ende)
        {
            if (_richtetEin) throw new Meldung("Es wird gerade schon eingerichtet.");
            _richtetEin = true;
        }
        var erg = _ergebnisse = new(ids.Distinct().Select(i => KeyValuePair.Create(i, "wartet")));
        return Task.Run(async () =>
        {
            try
            {
                var fehler = await JeKameraAsync(ids, 4, async (k, z) =>
                {
                    erg[k.Id] = "sendet";
                    await MitZugangAsync(k, async x => { await YiHack.EinrichtenAsync(k.Adresse, werte, x, _ende.Token); return true; });
                    if (was.Benutzer is not null)
                        ablage.Ersetzen(k.Id, x => x with { BenutzerNeu = was.Benutzer, PasswortNeuGeschuetzt = Schuetzen(was.Passwort!) });
                    if (neustart)
                    {
                        try { await NeuStartenAsync(k, z); }
                        catch (Meldung ex) { throw new Meldung("übertragen, aber kein Neustart: " + ex.Message, ex); }
                    }
                    erg[k.Id] = "übertragen";
                });
                foreach (var (id, f) in fehler) erg[id] = f;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                foreach (var id in erg.Where(e => e.Value is "wartet" or "sendet").Select(e => e.Key)) erg[id] = "Fehler: " + ex.Message;
            }
            finally { _richtetEin = false; }
        });
    }

    // ---- Kameraliste --------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<object>> SuchenAsync(CancellationToken ct)
    {
        var da = ablage.Liste().Where(k => k.Art != Art.usb).Select(k => k.Art == Art.yi ? k.Adresse.Split(':')[0] : new Uri(k.Adresse).Host).ToHashSet();
        return [.. (await Suche.StartenAsync(ct)).Select(f => new { art = f.Art.ToString(), name = f.Name, rechner = f.Rechner, adresse = f.Adresse, passwort = f.Passwort, drin = da.Contains(f.Rechner) })];
    }

    /// <summary>
    /// Nimmt eine Kamera auf oder ändert sie. Die Adresse darf ein Rechner mit yi-hack sein, ein ONVIF-Dienst,
    /// ein Livebild oder bei Webcams ihr Name. Gespeichert wird erst, wenn die Kamera geantwortet hat, außer bei einem Livebild.
    /// </summary>
    /// <param name="passwort">Null lässt beim Ändern das alte Passwort stehen.</param>
    public async Task<string> SpeichernAsync(string? id, Art art, string name, string adresse, string benutzer, string? passwort, CancellationToken ct)
    {
        name = name.Trim();
        if (name.Length is 0 or > 60) throw new Meldung("Gib der Kamera einen Namen mit höchstens 60 Zeichen.");
        var alt = id is null ? null : Finden(id);
        var k = (alt ?? new()) with { Name = name, Art = alt?.Art ?? art };
        adresse = adresse.Trim();
        benutzer = benutzer.Trim();
        passwort ??= alt is null || alt.Benutzer != benutzer ? "" : Zugang(alt).Passwort;
        if (benutzer.Length == 0) passwort = "";
        var z = new Zugang(benutzer, passwort);
        if (alt is null && art == Art.netz && await YiRechnerAsync(adresse, z, ct) is { } yiRechner) k = k with { Art = Art.yi, Adresse = adresse = yiRechner };

        if (k.Art == Art.yi)
        {
            k = k with { Adresse = Adressen.Rechner(adresse) };
            // Ein reiner Namenswechsel soll auch gehen, wenn die Kamera gerade aus ist.
            if (alt is null || alt.Adresse != k.Adresse || alt.Benutzer != benutzer || Zugang(alt) != z)
            {
                if (!YiHack.IstYiHack(await YiHack.StatusAsync(k.Adresse, z, ct))) throw new Meldung("Unter dieser Adresse antwortet keine Kamera mit yi-hack-MStar.");
                var system = await YiHack.KonfigAsync(k.Adresse, "system", z, ct);
                k = k with { RtspPort = int.TryParse(system.GetValueOrDefault("RTSP_PORT"), out var p) && p is > 0 and < 65536 ? p : 554, BenutzerNeu = "", PasswortNeuGeschuetzt = "" };
            }
        }
        else if (k.Art == Art.netz)
        {
            if (alt is null && adresse.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && adresse.Contains("/onvif/", StringComparison.OrdinalIgnoreCase))
            {
                var (gross, klein) = await Onvif.AdressenAsync(adresse, z, ct);
                k = k with { Adresse = gross, AdresseKlein = klein };
            }
            else
            {
                var (a, aus) = Adressen.Livebild(adresse);
                if (aus is not null && benutzer.Length == 0) z = aus;
                k = k with { Adresse = a, AdresseKlein = alt?.Adresse == a ? alt.AdresseKlein : "" };
            }
        }
        else if (adresse.Length == 0) throw new Meldung("Es ist keine Webcam gewählt.");
        else k = k with { Adresse = adresse };

        k = k with { Benutzer = z.Benutzer, PasswortGeschuetzt = Schuetzen(z.Passwort) };
        ablage.Aendern(l =>
        {
            if (l.Any(x => x.Id != k.Id && x.Art == k.Art && string.Equals(x.Adresse, k.Adresse, StringComparison.OrdinalIgnoreCase))) throw new Meldung("Diese Kamera ist schon in der Liste.");
            return alt is null ? l.Append(k) : l.Select(x => x.Id == k.Id ? k : x);
        });
        var neu = Z(k.Id);
        if (k != alt && (alt is null || alt with { Name = name } != k)) (neu.Erreichbar, neu.Fehler, neu.YiGrund, neu.YiErneut) = (null, "", "", default);
        return k.Id;
    }

    /// <summary>Der Rechner, falls hinter einer ONVIF-Adresse oder einem Livebild eine Kamera mit yi-hack steckt.</summary>
    private static async Task<string?> YiRechnerAsync(string adresse, Zugang z, CancellationToken ct)
    {
        if (!Uri.TryCreate(adresse, UriKind.Absolute, out var u) || !(SiehtNachYiAus(u) || (u.Scheme == "http" && u.AbsolutePath.Contains("/onvif/", StringComparison.OrdinalIgnoreCase)))) return null;
        var rechner = u.Scheme == "http" ? u.Authority : u.Host;
        if (u.UserInfo.Length > 0 && z.Benutzer.Length == 0) return null;   // stellt sich gleich danach selbst um
        try { return YiHack.IstYiHack(await YiHack.StatusAsync(rechner, z, ct)) ? rechner : null; }
        catch (Meldung) { return null; }
    }

    /// <summary>Dreht das angezeigte Bild um 90° im Uhrzeigersinn weiter. Auf der Kamera ändert sich nichts.</summary>
    public void Drehen(string id)
    {
        Finden(id);
        ablage.Ersetzen(id, k => k.Weitergedreht() with { BildEingestellt = true });
    }

    /// <summary>Legt fest, was vom gedrehten Bild zu sehen ist. Auf der Kamera ändert sich nichts.</summary>
    public void Zuschneiden(string id, Bereich? zuschnitt, IReadOnlyList<Bereich> verdeckt)
    {
        Finden(id);
        if (verdeckt.Count > 50) throw new Meldung("Mehr als 50 ausgeblendete Stellen gehen nicht.");
        ablage.Ersetzen(id, k => k with { Zuschnitt = AusAshtaPrint.Gueltig(zuschnitt), Verdeckt = [.. verdeckt.Select(AusAshtaPrint.Gueltig).OfType<Bereich>()], BildEingestellt = true });
    }

    /// <summary>Einmal je Kamera. Danach gilt, was in AshtaCam eingestellt ist.</summary>
    private void BilderUebernehmen()
    {
        if (AshtaPrint is null) return;
        var liste = ablage.Liste();
        foreach (var k in liste.Where(k => !k.BildEingestellt))
            if (AshtaPrint.Uebernehmen(k, liste) is { } neu)
                ablage.Ersetzen(k.Id, x => x.BildEingestellt ? x : x with { Drehung = neu.Drehung, Zuschnitt = neu.Zuschnitt, Verdeckt = neu.Verdeckt, BildEingestellt = true });
    }

    public void Entfernen(string id)
    {
        ablage.Aendern(l => l.Where(k => k.Id != id));
        _z.TryRemove(id, out _);
    }

    public async ValueTask DisposeAsync()
    {
        _ende.Cancel();
        if (_schleife is not null) await _schleife;
        await _serverDran.WaitAsync();   // ein gerade startendes go2rtc muss mit weg
        _server?.Dispose();
    }
}
