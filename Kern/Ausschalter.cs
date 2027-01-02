using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace AshtaPrint.Kern;

/// <summary>Heizung mit Ist- und Solltemperatur. Name wie bei OctoPrint: tool0, tool1, bed, chamber.</summary>
public sealed record Heizung(string Name, double? Ist, double? Soll);

/// <summary>Bereit heißt: verbunden, und es läuft, pausiert oder beginnt gerade kein Druck.</summary>
public sealed record Druckerlage(bool Verbunden, bool Bereit, IReadOnlyList<Heizung> Heizungen);

/// <summary>Der Ablauf wurde angehalten. Die Meldung sagt, warum und was noch an ist.</summary>
public sealed class AusschaltenAngehalten(string text, Exception? grund = null) : Exception(text, grund);

/// <summary>
/// Schaltet der Reihe nach Heizungen, Raspberry Pi und Steckdosen aus. Im Zweifel hält der Ablauf an und lässt den Strom an:
/// Ohne Strom fehlt einer heißen Düse der Lüfter, und ein laufender Pi kann seine Speicherkarte beschädigen.
/// </summary>
public sealed class Ausschalter(OctoPrintClient pi, Shelly? shelly, string shellyKennung, IReadOnlyList<int> steckdosen, Func<CancellationToken, Task<bool>> piLebt)
{
    public const double KuehlGenug = 50;
    private const int BisWegInFolge = 5;

    /// <summary>Nur für Tests, damit sie nicht minutenlang warten.</summary>
    public Func<TimeSpan, CancellationToken, Task> Warte { get; init; } = Task.Delay;

    /// <summary>Der Pi hat den Befehl zum Herunterfahren angenommen. Ab hier lässt er sich nicht mehr aufhalten.</summary>
    public bool PiFaehrtHerunter { get; private set; }

    /// <summary>Prüft alles, was ohne Folgen prüfbar ist. Wirft mit einer verständlichen Meldung.</summary>
    public async Task VorpruefenAsync(CancellationToken ct = default)
    {
        await pi.HerunterfahrenPruefenAsync(ct);
        if (!await piLebt(ct)) throw new AusschaltenAngehalten("AshtaPrint kann nicht erkennen, ob der Pi noch läuft. Deshalb schaltet es nichts aus.");
        if (shelly is null) return;
        // Der Router kann Adressen neu vergeben. Eine fremde Shelly darf nicht geschaltet werden.
        if (await shelly.KennungAsync(ct) != shellyKennung)
            throw new AusschaltenAngehalten("Unter der eingetragenen Adresse antwortet eine andere Shelly als beim Einrichten. Frag die Steckdosen bitte neu ab.");
        var da = await shelly.SteckdosenAsync(ct);
        if (steckdosen.Any(n => da.All(d => d.Nummer != n))) throw new AusschaltenAngehalten("Eine der gewählten Steckdosen gibt es an dieser Shelly nicht. Frag sie bitte neu ab.");
    }

    /// <param name="ohneDrucker">Auch dann, wenn OctoPrint nicht mit dem Drucker verbunden ist und die Temperatur deshalb unbekannt bleibt.</param>
    /// <returns>Abschließende Meldung.</returns>
    public async Task<string> LaufenAsync(Action<string> melde, bool ohneDrucker, CancellationToken ct = default)
    {
        melde("Prüfe Drucker, Pi und Steckdosen …");
        await VorpruefenAsync(ct);
        await AbkuehlenAsync(melde, ohneDrucker, ct);

        melde("Fahre den Raspberry Pi herunter …");
        await pi.HerunterfahrenAsync(ct);
        PiFaehrtHerunter = true;
        await BisPiWegAsync(ct);
        if (shelly is null) return "Fertig. Der Pi antwortet nicht mehr. Warte noch etwa 20 Sekunden, bevor du ihm den Strom nimmst.";

        melde("Der Pi antwortet nicht mehr. Zur Sicherheit noch 20 Sekunden …");
        await Warte(TimeSpan.FromSeconds(20), ct);
        if (await piLebt(ct)) throw new AusschaltenAngehalten("Der Pi antwortet wieder, vielleicht hat er nur neu gestartet. Die Steckdosen bleiben an.");

        melde("Schalte die Steckdosen aus …");
        return await SteckdosenAusAsync(ct);
    }

    private async Task AbkuehlenAsync(Action<string> melde, bool ohneDrucker, CancellationToken ct)
    {
        var lage = await pi.LageAsync(ct);
        if (!lage.Verbunden)
        {
            if (ohneDrucker) return;
            throw new AusschaltenAngehalten("OctoPrint ist nicht mit dem Drucker verbunden. Ob die Düse noch heiß ist, lässt sich deshalb nicht prüfen. Es bleibt alles an.");
        }
        Sicherstellen(lage);
        if (lage.Heizungen.Any(h => h.Soll > 0))
        {
            melde("Schalte die Heizungen aus …");
            await pi.HeizungenAusAsync(lage.Heizungen, ct);
        }

        int fehler = 0;
        string? letzte = null;
        for (int runde = 0; runde < 720; runde++)   // höchstens eine Stunde
        {
            try { lage = await pi.LageAsync(ct); fehler = 0; }
            catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                if (++fehler >= 6) throw new AusschaltenAngehalten("OctoPrint antwortet beim Abkühlen nicht mehr. Es bleibt alles an.", ex);
                await Warte(TimeSpan.FromSeconds(5), ct);
                continue;
            }
            Sicherstellen(lage);
            bool heizt = lage.Heizungen.Any(h => h.Soll > 0);
            // OctoPrint zeigt die neue Solltemperatur erst nach der nächsten Meldung des Druckers.
            if (heizt && runde >= 6) throw new AusschaltenAngehalten("Eine Heizung ist wieder an, vielleicht bedient gerade jemand den Drucker. Es bleibt alles an.");
            var duesen = lage.Heizungen.Where(h => h.Name.StartsWith("tool") && h.Ist is not null).Select(h => h.Ist!.Value).ToList();
            if (duesen.Count == 0) throw new AusschaltenAngehalten("OctoPrint kennt die Temperatur der Düse nicht. Es bleibt alles an.");
            if (!heizt && duesen.Max() < KuehlGenug) return;
            var text = $"Warte, bis die Düse unter {KuehlGenug:0} °C ist. Jetzt: {duesen.Max():0} °C";
            if (text != letzte) melde(letzte = text);
            await Warte(TimeSpan.FromSeconds(5), ct);
        }
        throw new AusschaltenAngehalten("Die Düse ist nach einer Stunde noch nicht abgekühlt. Es bleibt alles an, schau bitte nach dem Drucker.");
    }

    private static void Sicherstellen(Druckerlage l)
    {
        if (!l.Verbunden) throw new AusschaltenAngehalten("OctoPrint hat die Verbindung zum Drucker verloren. Es bleibt alles an.");
        if (!l.Bereit) throw new AusschaltenAngehalten("Es läuft, pausiert oder beginnt gerade ein Druck. Es bleibt alles an.");
    }

    private async Task BisPiWegAsync(CancellationToken ct)
    {
        int weg = 0;
        for (int runde = 0; runde < 120; runde++)   // etwa vier Minuten, mit den Wartezeiten beim Prüfen eher mehr
        {
            await Warte(TimeSpan.FromSeconds(2), ct);
            bool lebt = await piLebt(ct);
            // Fällt am PC das Netz aus, sieht der Pi auch wie aus. Deshalb zählt das nur, solange die Shelly antwortet.
            weg = !lebt && (shelly is null || await AntwortetAsync(shelly, ct)) ? weg + 1 : 0;
            if (weg >= BisWegInFolge) return;
        }
        throw new AusschaltenAngehalten("Es ist nicht sicher, dass der Pi heruntergefahren ist. Die Steckdosen bleiben deshalb an.");
    }

    private static async Task<bool> AntwortetAsync(Shelly s, CancellationToken ct)
    {
        try { await s.KennungAsync(ct); return true; }
        catch (Exception ex) when (ex is Shelly.NichtErreichbar or InvalidOperationException or UnauthorizedAccessException) { return false; }
    }

    private async Task<string> SteckdosenAusAsync(CancellationToken ct)
    {
        // Seit der ersten Prüfung ist Zeit vergangen: noch einmal nachsehen, ob es dasselbe Gerät ist.
        if (await shelly!.KennungAsync(ct) != shellyKennung) throw new AusschaltenAngehalten("Unter der Adresse antwortet jetzt eine andere Shelly. Die Steckdosen bleiben an.");
        var offen = new List<string>();
        foreach (int n in steckdosen)
        {
            for (int versuch = 1; ; versuch++)
            {
                try
                {
                    if (await shelly.AusAsync(n, ct)) break;
                    if (versuch == 3) { offen.Add($"Steckdose {n + 1} ist noch an."); break; }
                }
                // Hängt ein Teil des Netzwerks an einer der Dosen, kommt keine Antwort mehr. Die übrigen trotzdem versuchen.
                catch (Shelly.NichtErreichbar) { if (versuch == 3) { offen.Add($"Steckdose {n + 1}: keine Rückmeldung mehr."); break; } }
                catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException) { offen.Add($"Steckdose {n + 1}: {Klartext.Fuer(ex)}"); break; }
                await Warte(TimeSpan.FromSeconds(2), ct);
            }
        }
        if (offen.Count > 0) throw new AusschaltenAngehalten("Der Pi ist aus, aber schau bitte nach den Steckdosen:\n" + string.Join("\n", offen));
        return "Fertig. Der Pi und die gewählten Steckdosen sind aus.";
    }

    /// <summary>
    /// Merkt sich die Adressen des Pi und liefert eine Prüfung, ob er noch läuft. Der Name selbst taugt dafür nicht:
    /// Ein Name wie octopi.local ist nur auffindbar, solange der Pi an ist.
    /// </summary>
    public static async Task<Func<CancellationToken, Task<bool>>> LebenszeichenAsync(Uri octoprint, CancellationToken ct = default)
    {
        IPAddress[] ips;
        try { ips = await Dns.GetHostAddressesAsync(octoprint.DnsSafeHost, ct).WaitAsync(TimeSpan.FromSeconds(15), ct); }
        catch (Exception ex) when (ex is SocketException or TimeoutException) { throw new AusschaltenAngehalten("Der Pi wurde im Netz nicht gefunden. Es bleibt alles an.", ex); }
        return async c =>
        {
            var antworten = await Task.WhenAll(ips.SelectMany(ip => new[] { PingAsync(ip), AnschlussAsync(ip, octoprint.Port, c), AnschlussAsync(ip, 22, c) }));
            c.ThrowIfCancellationRequested();
            return antworten.Contains(true);
        };

        static async Task<bool> PingAsync(IPAddress ip)
        {
            using var p = new Ping();
            try { return (await p.SendPingAsync(ip, 2000)).Status == IPStatus.Success; }
            catch (PingException) { return false; }
        }
        // Auch „Verbindung abgelehnt“ ist eine Antwort: OctoPrint ist dann schon zu, der Rechner aber noch an.
        static async Task<bool> AnschlussAsync(IPAddress ip, int port, CancellationToken c)
        {
            using var zeit = CancellationTokenSource.CreateLinkedTokenSource(c);
            zeit.CancelAfter(3500);   // Windows meldet „abgelehnt“ erst nach etwa zwei Sekunden
            using var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try { await s.ConnectAsync(ip, port, zeit.Token); return true; }
            catch (SocketException ex) { return ex.SocketErrorCode is SocketError.ConnectionRefused or SocketError.ConnectionReset; }
            catch (OperationCanceledException) { return false; }
        }
    }
}

/// <summary>Beobachtet einen laufenden Druck für „Nach dem Druck ausschalten“.</summary>
public static class Druckende
{
    public enum Lage { Laeuft, Fertig, Gescheitert }

    /// <summary>Nur ein Druck, der bei 100 % endet, gilt als fertig. Nach Abbruch oder Fehler soll niemand von allein ausschalten.</summary>
    public static Lage Von(DruckStatus s) => s.Zustand switch
    {
        "Operational" => s.Prozent >= 99.9 ? Lage.Fertig : Lage.Gescheitert,
        _ when s.Zustand.StartsWith("Offline") || s.Zustand.StartsWith("Error") || s.Zustand is "Unbekannt" => Lage.Gescheitert,
        _ => Lage.Laeuft,
    };

    public static bool KannBeobachtetWerden(DruckStatus? s) => s is not null && Von(s) == Lage.Laeuft;
}
