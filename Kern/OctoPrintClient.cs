using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;

namespace AshtaPrint.Kern;

public sealed record DruckStatus(string Zustand, double? Duese, double? DueseSoll, double? Bett, double? BettSoll,
    string? Datei, string? DateiOrt, string? DateiPfad, double? Prozent, TimeSpan? Rest, string? Fehler, TimeSpan? Gedruckt = null, long? Position = null)
{
    /// <summary>Zustand auf Deutsch. Unbekannte Texte bleiben, wie OctoPrint sie liefert.</summary>
    public string ZustandDeutsch => Zustand switch
    {
        "Operational" => "Bereit",
        "Printing" => "Druckt",
        "Printing from SD" => "Druckt von SD-Karte",
        "Starting" or "Starting print from SD" => "Startet",
        "Pausing" => "Hält an",
        "Paused" => "Pausiert",
        "Resuming" => "Setzt fort",
        "Finishing" => "Schließt ab",
        "Cancelling" => "Bricht ab",
        "Opening serial connection" or "Opening serial port" or "Connecting" => "Verbindet sich mit dem Drucker",
        "Detecting" or "Detecting serial connection" or "Detecting serial port" or "Detecting baudrate" => "Sucht den Drucker",
        "Starting to send file to SD" or "Sending file to SD" or "Transferring file to SD" or "Transferring file to printer" => "Überträgt eine Datei zum Drucker",
        "Error" => "Fehler",
        _ when Zustand.StartsWith("Error:") => "Fehler",
        _ when Zustand.StartsWith("Unknown State") => "Unbekannt",
        "Offline" => "Drucker nicht verbunden",
        _ when Zustand.StartsWith("Offline after error") => "Nach Fehler getrennt",
        _ => Zustand,
    };
}

/// <summary>Eine Druckdatei auf dem Pi. Gedruckt ist null, wenn OctoPrint keinen Druck davon kennt.</summary>
public sealed record PiDatei(string Name, string Pfad, DateTimeOffset? Gedruckt, bool Erfolg, DateTimeOffset? Hochgeladen);

/// <summary>So hat OctoPrint die Datei abgelegt. Der Name kann vom Original abweichen.</summary>
public sealed record Hochgeladen(string Name, bool DruckGestartet);

/// <summary>Größe und Änderungszeit einer Datei auf dem Pi. Daran ist zu erkennen, ob es noch dieselbe ist.</summary>
public sealed record PiStand(string Pfad, long Groesse, long Geaendert);

/// <summary>Die hochgeladene Datei fehlt auf dem Pi oder wurde dort ersetzt.</summary>
public sealed class DateiVeraendert(string pfad) : Exception($"„{pfad}“ wurde auf dem Pi gelöscht oder ersetzt. Bitte lade die Datei noch einmal hoch.");

/// <summary>Antwort auf eine Verbindungsanfrage: Diese Seite öffnet der Benutzer und bestätigt dort.</summary>
public sealed record Anfrage(string Token, string? BestaetigungsSeite);

/// <summary>
/// Liest Daten aus OctoPrint. Geschrieben wird nur hier: die Anfrage nach einem Anwendungsschlüssel,
/// für „Alles ausschalten“ die Heizungen auf 0 und das Herunterfahren, und beim Hochladen einer Druckdatei, auf
/// Wunsch mit Druckstart. Alles davon löst nur ein Klick aus, auch ein Druck auf das Menü am Drucker. Die KI hat darauf keinen
/// Zugriff. Von selbst schickt AshtaPrint dem Drucker nur harmlose Befehle: M115 (welche Firmware?), M73 und M117 (Anzeige).
/// </summary>
public sealed class OctoPrintClient : IDisposable
{
    public const string AppName = "AshtaPrint";
    private readonly HttpClient _http;
    private readonly HttpClient _kamera;
    private readonly HttpClient _hochladen;
    private readonly HttpClient _anmeldung;
    private readonly Uri _basis;
    public Uri Basis => _basis;

    public OctoPrintClient(string adresse, string? schluessel = null, HttpMessageHandler? handler = null)
    {
        _basis = BasisAdresse(adresse);
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.BaseAddress = _basis;
        _http.Timeout = TimeSpan.FromSeconds(15);
        // Eigener Zugang ohne Schlüssel: Die Kamera kann auf einem anderen Gerät laufen.
        _kamera = handler is null ? new HttpClient() : new HttpClient(handler);
        _kamera.Timeout = TimeSpan.FromSeconds(6);
        _kamera.MaxResponseContentBufferSize = 20 * 1024 * 1024;
        // Große Dateien brauchen über ein langsames WLAN länger als jede andere Anfrage.
        _hochladen = handler is null ? new HttpClient() : new HttpClient(handler);
        _hochladen.BaseAddress = _basis;
        _hochladen.Timeout = TimeSpan.FromMinutes(15);
        // Ohne Cookies, damit die Sitzung der Push-Schnittstelle nicht an den übrigen Anfragen hängt.
        _anmeldung = new HttpClient(handler ?? new HttpClientHandler { UseCookies = false }) { BaseAddress = _basis, Timeout = TimeSpan.FromSeconds(15) };
        if (!string.IsNullOrEmpty(schluessel))
            _http.DefaultRequestHeaders.Authorization = _anmeldung.DefaultRequestHeaders.Authorization = _hochladen.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", schluessel);
    }

    public static Uri BasisAdresse(string adresse)
    {
        adresse = adresse.Trim();
        if (!adresse.Contains("://")) adresse = "http://" + adresse;
        if (!Uri.TryCreate(adresse.TrimEnd('/') + "/", UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))
            throw new ArgumentException("Die Adresse von OctoPrint ist ungültig.");
        return u;
    }

    /// <summary>Webadresse auf einem anderen Rechner als OctoPrint. Der Port zählt nicht, die Kamera hat oft einen eigenen.</summary>
    public static bool FuehrtNachAussen(Uri basis, string ziel) =>
        Uri.TryCreate(ziel, UriKind.Absolute, out var u) && u.Scheme is ("http" or "https")
        && !string.Equals(u.Host, basis.Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>Nimmt der Rechner unter dieser Adresse überhaupt Verbindungen an? Sagt nichts darüber, ob OctoPrint schon bereit ist.</summary>
    public static async Task<bool> ErreichbarAsync(Uri adresse, TimeSpan hoechstens, CancellationToken ct = default)
    {
        // Grenze von außen: Die Namenssuche des Systems lässt sich nicht zuverlässig abbrechen und kann viele Sekunden dauern.
        try { return await Task.Run(() => VerbindungMoeglichAsync(adresse, hoechstens, ct), ct).WaitAsync(hoechstens, ct); }
        catch (TimeoutException) { return false; }
    }

    private static async Task<bool> VerbindungMoeglichAsync(Uri adresse, TimeSpan hoechstens, CancellationToken ct)
    {
        using var zeit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        zeit.CancelAfter(hoechstens);
        try
        {
            // Alle Adressen zugleich: Zu einem .local-Namen gehört oft eine IPv6-Adresse, die nicht antwortet.
            var versuche = (await Dns.GetHostAddressesAsync(adresse.DnsSafeHost, zeit.Token)).Select(VerbindetAsync).ToList();
            while (versuche.Count > 0)
            {
                var fertig = await Task.WhenAny(versuche);
                versuche.Remove(fertig);
                if (await fertig) { zeit.Cancel(); return true; }
            }
            ct.ThrowIfCancellationRequested();
            return false;
        }
        catch (SocketException) { return false; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }

        async Task<bool> VerbindetAsync(IPAddress ip)
        {
            using var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try { await s.ConnectAsync(ip, adresse.Port, zeit.Token); return true; }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException) { return false; }
        }
    }

    public async Task<bool> KannAnfragenAsync(CancellationToken ct = default)
    {
        using var r = await _http.GetAsync("plugin/appkeys/probe", ct);
        return r.StatusCode == HttpStatusCode.NoContent;
    }

    public async Task<Anfrage> SchluesselAnfragenAsync(CancellationToken ct = default)
    {
        using var r = await _http.PostAsJsonAsync("plugin/appkeys/request", new { app = AppName }, ct);
        r.EnsureSuccessStatusCode();
        string? token = null, dialog = null;
        var text = await r.Content.ReadAsStringAsync(ct);
        if (text.TrimStart().StartsWith('{'))
        {
            using var doc = JsonDocument.Parse(text);
            token = Text(doc.RootElement, "app_token");
            dialog = Text(doc.RootElement, "auth_dialog");
        }
        token ??= r.Headers.Location?.OriginalString.TrimEnd('/').Split('/')[^1];
        if (string.IsNullOrEmpty(token)) throw new InvalidOperationException("OctoPrint hat kein Anfrage-Token geliefert.");
        // Nur Seiten desselben Servers öffnen.
        if (dialog is not null)
            dialog = Uri.TryCreate(_basis, dialog, out var u) && u.Host == _basis.Host && u.Scheme is "http" or "https" ? u.ToString() : null;
        return new Anfrage(token, dialog);
    }

    /// <summary>Fragt jede Sekunde nach. Liefert den Schlüssel oder null bei Ablehnung bzw. Zeitablauf.</summary>
    public async Task<string?> AufSchluesselWartenAsync(Anfrage a, CancellationToken ct = default)
    {
        while (true)
        {
            using var r = await _http.GetAsync("plugin/appkeys/request/" + Uri.EscapeDataString(a.Token), ct);
            if (r.StatusCode == HttpStatusCode.OK)
            {
                using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                return Text(doc.RootElement, "api_key");
            }
            if (r.StatusCode == HttpStatusCode.NotFound) return null;
            r.EnsureSuccessStatusCode();
            await Task.Delay(1000, ct);
        }
    }

    public async Task<DruckStatus> StatusAsync(CancellationToken ct = default)
    {
        using var job = await JsonAsync("api/job", ct) ?? throw new InvalidOperationException("OctoPrint liefert keinen Status.");
        // 409: Der Drucker ist nicht verbunden. Das ist ein normaler Zustand, kein Fehler.
        using var drucker = await JsonAsync("api/printer?exclude=storage,sd", ct);

        var j = job.RootElement;
        var datei = Kind(Kind(j, "job"), "file");
        var fortschritt = Kind(j, "progress");
        var temp = Kind(drucker?.RootElement, "temperature");
        var duese = Kind(temp, "tool0");
        var bett = Kind(temp, "bed");
        return new DruckStatus(
            Text(j, "state") ?? "Unbekannt",
            Zahl(duese, "actual"), Zahl(duese, "target"), Zahl(bett, "actual"), Zahl(bett, "target"),
            Text(datei, "display") ?? Text(datei, "name"), Text(datei, "origin"), Text(datei, "path"),
            // Lieber selbst rechnen: „completion“ kann ein Wert sein, den AshtaPrint vor einer Minute ans Display geschickt hat.
            Zahl(fortschritt, "filepos") is { } stelle && Zahl(datei, "size") is > 0 and var groesse ? Math.Min(100, stelle / groesse * 100) : Zahl(fortschritt, "completion"),
            Zahl(fortschritt, "printTimeLeft") is { } s ? TimeSpan.FromSeconds(s) : null,
            Text(j, "error"),
            Zahl(fortschritt, "printTime") is { } g ? TimeSpan.FromSeconds(g) : null,
            (long?)Zahl(fortschritt, "filepos"));
    }

    /// <summary>Letzte Fehlermeldung, die OctoPrint kennt. Null, wenn es keine gibt oder OctoPrint zu alt dafür ist.</summary>
    public async Task<DruckerFehler?> LetzterFehlerAsync(CancellationToken ct = default)
    {
        using var r = await _http.GetAsync("api/printer/error", ct);
        if (r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict) return null;
        Pruefen(r);
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        return Text(doc.RootElement, "error") is { Length: > 0 } t ? new DruckerFehler(t, Text(doc.RootElement, "consequence")) : null;
    }

    /// <summary>Druckdateien im Speicher des Pi, zuletzt gedruckte zuerst.</summary>
    public async Task<IReadOnlyList<PiDatei>> DateienAsync(CancellationToken ct = default)
    {
        using var doc = await JsonAsync("api/files/local?recursive=true", ct);
        var alle = new List<PiDatei>();
        Sammle(Kind(doc?.RootElement, "files"));
        return [.. alle.OrderByDescending(d => d.Gedruckt ?? DateTimeOffset.MinValue).ThenByDescending(d => d.Hochgeladen ?? DateTimeOffset.MinValue)];

        void Sammle(JsonElement? liste)
        {
            if (liste is not { ValueKind: JsonValueKind.Array } l) return;
            foreach (var e in l.EnumerateArray())
            {
                if (Text(e, "type") == "folder") { Sammle(Kind(e, "children")); continue; }
                if (Text(e, "type") != "machinecode" || Text(e, "path") is not { } pfad) continue;
                var letzter = Kind(Kind(e, "prints"), "last");
                alle.Add(new PiDatei(Text(e, "display") ?? Text(e, "name") ?? pfad, pfad, Zeitpunkt(letzter),
                    Kind(letzter, "success") is { ValueKind: JsonValueKind.True }, Zeitpunkt(e)));
            }
        }
        static DateTimeOffset? Zeitpunkt(JsonElement? e) =>
            Zahl(e, "date") is > 0 and < 1e11 and var s ? DateTimeOffset.FromUnixTimeSeconds((long)s) : null;
    }

    /// <summary>Lädt eine G-Code-Datei vom Pi und wertet sie aus.</summary>
    public async Task<GcodeInfo> DateiLesenAsync(string ort, string pfad, CancellationToken ct = default)
    {
        using var r = await DownloadAsync(ort, pfad, null, ct);
        await using var s = await r!.Content.ReadAsStreamAsync(ct);
        return await GcodeInfo.LesenAsync(s, ct);
    }

    /// <summary>Wie DateiLesenAsync, aber null, wenn die Datei so groß ist, dass sie den Pi während eines Drucks belasten könnte.</summary>
    public async Task<GcodeInfo?> KleineDateiLesenAsync(string pfad, CancellationToken ct = default)
    {
        using var r = await DownloadAsync("local", pfad, Zeitplan.GroessteDatei, ct);
        if (r is null) return null;
        await using var s = await r.Content.ReadAsStreamAsync(ct);
        return await GcodeInfo.LesenAsync(s, ct);
    }

    /// <summary>
    /// Zeitangaben von Cura aus einer Datei auf dem Pi. Null, wenn keine darin stehen oder die Datei zu groß ist: OctoPrint 2.0
    /// kann keine Teilabrufe und liest für jeden Download die ganze Datei in den Speicher des Pi.
    /// </summary>
    public async Task<Zeitplan?> ZeitplanAsync(string pfad, CancellationToken ct = default)
    {
        using var r = await DownloadAsync("local", pfad, Zeitplan.GroessteDatei, ct);
        if (r is null) return null;
        await using var s = await r.Content.ReadAsStreamAsync(ct);
        return await Zeitplan.LesenAsync(s, ct);
    }

    /// <param name="hoechstens">Größte erlaubte Datei. Ist sie größer oder ihre Größe unbekannt, wird nichts geladen und das Ergebnis ist null.</param>
    private async Task<HttpResponseMessage?> DownloadAsync(string ort, string pfad, long? hoechstens, CancellationToken ct)
    {
        var teil = string.Join('/', pfad.Split('/').Select(Uri.EscapeDataString));
        using var eintrag = await JsonAsync($"api/files/{Uri.EscapeDataString(ort)}/{teil}", ct);
        if (hoechstens is { } h && !(Zahl(eintrag?.RootElement, "size") <= h)) return null;
        var link = Text(Kind(eintrag?.RootElement, "refs"), "download")
            ?? throw new InvalidOperationException("Diese Datei lässt sich nicht herunterladen. Bei Dateien auf der SD-Karte geht das nicht.");
        // Den Schlüssel nur an den eigenen Server schicken, auch wenn der Link anders lautet.
        var ziel = new Uri(_basis, new Uri(_basis, link).PathAndQuery);
        using var anfrage = new HttpRequestMessage(HttpMethod.Get, ziel);
        var r = await _http.SendAsync(anfrage, HttpCompletionOption.ResponseHeadersRead, ct);
        try { Pruefen(r); }
        catch { r.Dispose(); throw; }
        return r;
    }

    /// <summary>Gibt es auf dem Pi schon eine Datei, die nach dem Hochladen überschrieben wäre? OctoPrint vergleicht den bereinigten Namen.</summary>
    public async Task<bool> GibtEsSchonAsync(string name, CancellationToken ct = default) =>
        (await DateienAsync(ct)).Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(d.Pfad, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Legt eine Druckdatei auf dem Pi ab. Mit drucken=true startet OctoPrint sie danach, aber nur, wenn der Drucker bereit ist
    /// und kein Druck läuft. Ob das geklappt hat, steht im Ergebnis.
    /// </summary>
    public async Task<Hochgeladen> HochladenAsync(string name, Stream inhalt, bool drucken, bool ueberschreiben, CancellationToken ct = default)
    {
        // Grenze und Namen selbst schreiben: .NET setzt sonst Anführungszeichen anders, als es der Upload-Teil von OctoPrint gewohnt ist.
        var grenze = "AshtaPrint" + Guid.NewGuid().ToString("N");
        using var form = new MultipartFormDataContent(grenze);
        form.Headers.Remove("Content-Type");
        form.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=" + grenze);

        var datei = new StreamContent(inhalt);
        datei.Headers.ContentType = new("application/octet-stream");
        datei.Headers.ContentDisposition = new("form-data") { Name = "\"file\"" };
        if (name.All(c => c is >= ' ' and < (char)127 and not ('"' or '\\'))) datei.Headers.ContentDisposition.FileName = "\"" + name + "\"";
        else datei.Headers.ContentDisposition.FileNameStar = name;
        form.Add(datei);
        Feld("print", drucken);
        Feld("noOverwrite", !ueberschreiben);

        HttpResponseMessage r;
        try { r = await _hochladen.PostAsync("api/files/local", form, ct); }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new InvalidOperationException("Die Verbindung zu OctoPrint ist beim Hochladen abgerissen. " +
                (drucken ? "Ob der Druck gestartet ist, weiß AshtaPrint nicht. Sieh bitte in OctoPrint nach." : "Versuch es bitte noch einmal."), ex);
        }
        using (r)
        {
            switch (r.StatusCode)
            {
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    throw new UnauthorizedAccessException("OctoPrint lehnt das Hochladen ab. Dem Benutzer, mit dem AshtaPrint verbunden ist, fehlt das Recht „File Upload“ (Dateien hochladen)" +
                        (ueberschreiben ? " oder „File Delete“ (Dateien löschen), das zum Überschreiben nötig ist." : "."));
                case HttpStatusCode.Conflict:
                    throw new InvalidOperationException(ueberschreiben
                        ? "OctoPrint überschreibt die Datei nicht, weil sie gerade gedruckt wird."
                        : "Auf dem Pi liegt schon eine Datei mit diesem Namen, oder sie wird gerade gedruckt.");
                case HttpStatusCode.RequestEntityTooLarge:
                    throw new InvalidOperationException("Die Datei ist für OctoPrint zu groß.");
            }
            if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"OctoPrint hat die Datei nicht angenommen (Fehler {(int)r.StatusCode}).");
            using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
            var eintrag = Kind(Kind(d.RootElement, "files"), "local") ?? Kind(d.RootElement, "file");
            return new(Text(eintrag, "path") ?? Text(eintrag, "name") ?? name, Kind(d.RootElement, "effectivePrint") is { ValueKind: JsonValueKind.True });
        }

        void Feld(string feld, bool wert)
        {
            var c = new StringContent(wert ? "true" : "false");
            c.Headers.ContentType = null;
            c.Headers.ContentDisposition = new("form-data") { Name = "\"" + feld + "\"" };
            form.Add(c);
        }
    }

    /// <summary>Null, wenn es die Datei nicht gibt oder OctoPrint Größe und Zeit nicht nennt.</summary>
    public async Task<PiStand?> StandAsync(string pfad, CancellationToken ct = default)
    {
        using var r = await _http.GetAsync(DateiAdresse(pfad), ct);
        if (r.StatusCode == HttpStatusCode.NotFound) return null;
        Pruefen(r);
        using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        return Zahl(d.RootElement, "size") is { } g && Zahl(d.RootElement, "date") is { } z ? new(pfad, (long)g, (long)z) : null;
    }

    /// <summary>Druckt eine Datei, die schon auf dem Pi liegt, aber nur, wenn es noch dieselbe ist.</summary>
    public async Task DruckenAsync(PiStand datei, CancellationToken ct = default)
    {
        if (await StandAsync(datei.Pfad, ct) != datei) throw new DateiVeraendert(datei.Pfad);
        using var inhalt = new StringContent("""{"command":"select","print":true}""", System.Text.Encoding.UTF8, "application/json");
        HttpResponseMessage r;
        try { r = await _http.PostAsync(DateiAdresse(datei.Pfad), inhalt, ct); }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new InvalidOperationException("OctoPrint hat nicht geantwortet. Ob der Druck gestartet ist, weiß AshtaPrint nicht. Sieh bitte in OctoPrint nach.", ex);
        }
        using (r)
        {
            switch (r.StatusCode)
            {
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    throw new UnauthorizedAccessException("OctoPrint lehnt den Druck ab. Dem Benutzer, mit dem AshtaPrint verbunden ist, fehlt das Recht „Print“ (Drucken) oder „File Select“ (Datei auswählen).");
                case HttpStatusCode.NotFound:
                    throw new DateiVeraendert(datei.Pfad);
                case HttpStatusCode.Conflict:
                    throw new InvalidOperationException("Der Drucker ist nicht bereit, oder es läuft schon ein Druck.");
            }
            if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"OctoPrint hat den Druck nicht gestartet (Fehler {(int)r.StatusCode}).");
        }
    }

    private static string DateiAdresse(string pfad) => "api/files/local/" + string.Join('/', pfad.Split('/').Select(Uri.EscapeDataString));

    /// <summary>Adressen und Drehung der Kamera aus den Einstellungen von OctoPrint.</summary>
    public async Task<Kamera> KameraAsync(CancellationToken ct = default)
    {
        using var doc = await JsonAsync("api/settings", ct);
        if (Kind(doc?.RootElement, "webcam") is not { ValueKind: JsonValueKind.Object } w)
            throw new InvalidOperationException("OctoPrint nennt keine Kamera. Vielleicht fehlt dem Benutzer in OctoPrint das Recht „Webcam“.");
        return Kamera.Aus(w, _basis);
    }

    /// <summary>Sucht die Adresse, unter der die Kamera wirklich ein Livebild aus JPG-Bildern liefert.</summary>
    public async Task<Uri> LivebildFindenAsync(Kamera kamera, CancellationToken ct = default)
    {
        var gruende = new List<string>();
        foreach (var adresse in kamera.Stroeme)
        {
            try
            {
                using var r = await _kamera.GetAsync(adresse, HttpCompletionOption.ResponseHeadersRead, ct);
                if (!r.IsSuccessStatusCode) { gruende.Add($"{adresse}: Antwort {(int)r.StatusCode}"); continue; }
                if (r.Content.Headers.ContentType?.MediaType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) == true) return adresse;
                gruende.Add($"{adresse}: kein Livebild");
            }
            catch (HttpRequestException) { gruende.Add($"{adresse}: keine Verbindung"); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { gruende.Add($"{adresse}: keine Antwort"); }
        }
        throw new InvalidOperationException("Die Kamera liefert hier kein Livebild. Versucht wurde:\n" + string.Join("\n", gruende));
    }

    /// <summary>Holt ein Einzelbild der Kamera, so wie sie es liefert. Drehen und Spiegeln stehen in der Kamera.</summary>
    public async Task<(byte[] Bild, Kamera Kamera)> KamerabildAsync(CancellationToken ct = default)
    {
        var kamera = await KameraAsync(ct);
        var gruende = new List<string>();
        foreach (var adresse in kamera.Adressen)
        {
            try
            {
                using var r = await _kamera.GetAsync(adresse, ct);
                if (!r.IsSuccessStatusCode) { gruende.Add($"{adresse}: Antwort {(int)r.StatusCode}"); continue; }
                var bild = await r.Content.ReadAsByteArrayAsync(ct);
                if (Kamera.IstBild(bild)) return (bild, kamera);
                gruende.Add($"{adresse}: kein Bild");
            }
            catch (HttpRequestException) { gruende.Add($"{adresse}: keine Verbindung"); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { gruende.Add($"{adresse}: keine Antwort"); }
        }
        throw new InvalidOperationException("Von der Kamera kam kein Bild. Versucht wurde:\n" + string.Join("\n", gruende));
    }

    /// <summary>Adresse der Push-Schnittstelle, über die auch die Weboberfläche von OctoPrint ihre Daten bekommt.</summary>
    public Uri PushAdresse => new UriBuilder(new Uri(_basis, "sockjs/websocket")) { Scheme = _basis.Scheme == "https" ? "wss" : "ws" }.Uri;

    /// <summary>Tauscht den Schlüssel gegen eine Sitzung für die Push-Schnittstelle.</summary>
    public async Task<Sitzung> AnmeldenAsync(CancellationToken ct = default)
    {
        using var inhalt = new StringContent("""{"passive":true}""", System.Text.Encoding.UTF8, "application/json");
        using var r = await _anmeldung.PostAsync("api/login", inhalt, ct);
        Pruefen(r);
        using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        if (Text(d.RootElement, "name") is not { } name || Text(d.RootElement, "session") is not { } sitzung)
            throw new UnauthorizedAccessException("OctoPrint kennt den Schlüssel nicht mehr.");
        using var r2 = await _anmeldung.GetAsync("api/currentuser", ct);
        Pruefen(r2);
        using var d2 = JsonDocument.Parse(await r2.Content.ReadAsStringAsync(ct));
        var rechte = Kind(d2.RootElement, "permissions") is { ValueKind: JsonValueKind.Array } l
            ? l.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToHashSet() : [];
        return new(name, sitzung, rechte);
    }

    /// <summary>Befehle an den Drucker. Absichtlich nur solche, die nichts bewegen und nichts heizen.</summary>
    public async Task DruckerbefehlAsync(CancellationToken ct, params string[] befehle)
    {
        if (befehle.Any(b => b.Split(' ')[0] is not ("M115" or "M73" or "M117") || b.Any(c => c is < ' ' or > '~')))
            throw new ArgumentException("Dieser Befehl ist nicht vorgesehen.");
        using var inhalt = new StringContent(JsonSerializer.Serialize(new { commands = befehle }), System.Text.Encoding.UTF8, "application/json");
        using var r = await _http.PostAsync("api/printer/command", inhalt, ct);
        Pruefen(r);
    }

    /// <summary>Druckzustand und alle Heizungen, für „Alles ausschalten“.</summary>
    public async Task<Druckerlage> LageAsync(CancellationToken ct = default)
    {
        using var d = await JsonAsync("api/printer?exclude=sd", ct);
        if (d is null) return new(false, false, []);
        var f = Kind(Kind(d.RootElement, "state"), "flags");
        bool An(string name) => Kind(f, name) is { ValueKind: JsonValueKind.True };
        bool bereit = An("operational") && An("ready")
            && !new[] { "printing", "paused", "pausing", "resuming", "cancelling", "finishing", "error", "closedOrError" }.Any(An);
        var heizungen = Kind(d.RootElement, "temperature") is { ValueKind: JsonValueKind.Object } t
            ? t.EnumerateObject().Where(h => h.Value.ValueKind == JsonValueKind.Object && h.Name != "history")
                .Select(h => new Heizung(h.Name, Zahl(h.Value, "actual"), Zahl(h.Value, "target"))).ToList() : [];
        return new(true, bereit, heizungen);
    }

    /// <summary>Setzt alle eingeschalteten Heizungen auf 0.</summary>
    public async Task HeizungenAusAsync(IReadOnlyList<Heizung> heizungen, CancellationToken ct = default)
    {
        var an = heizungen.Where(h => h.Soll > 0).Select(h => h.Name).ToList();
        var duesen = an.Where(n => n.StartsWith("tool")).ToDictionary(n => n, _ => 0);
        if (duesen.Count > 0) await Setze("api/printer/tool", new { command = "target", targets = duesen });
        if (an.Contains("bed")) await Setze("api/printer/bed", new { command = "target", target = 0 });
        if (an.Contains("chamber")) await Setze("api/printer/chamber", new { command = "target", target = 0 });

        async Task Setze(string pfad, object was)
        {
            // Mit fester Länge senden, ein Webserver vor OctoPrint kommt mit gestückelten Anfragen nicht immer zurecht.
            using var inhalt = new StringContent(JsonSerializer.Serialize(was), System.Text.Encoding.UTF8, "application/json");
            using var r = await _http.PostAsync(pfad, inhalt, ct);
            if (r.StatusCode == HttpStatusCode.Forbidden)
                throw new AusschaltenAngehalten("Zum Ausschalten der Heizungen fehlt in OctoPrint das Recht „Steuerung“ (Control). Es bleibt alles an.");
            r.EnsureSuccessStatusCode();
        }
    }

    /// <summary>Darf und kann dieser Zugang den Pi herunterfahren? Ändert nichts.</summary>
    public async Task HerunterfahrenPruefenAsync(CancellationToken ct = default)
    {
        using var r = await _http.GetAsync("api/system/commands/core", ct);
        if (r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized) throw new AusschaltenAngehalten(RechtFehlt);
        r.EnsureSuccessStatusCode();
        using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        if (d.RootElement.ValueKind != JsonValueKind.Array || !d.RootElement.EnumerateArray().Any(b => Text(b, "action") == "shutdown"))
            throw new AusschaltenAngehalten("In OctoPrint ist kein Befehl zum Herunterfahren eingerichtet (Einstellungen, Server). Bei OctoPi ist er ab Werk da.");
    }

    /// <summary>Kehrt nur zurück, wenn OctoPrint den Befehl angenommen hat.</summary>
    public async Task HerunterfahrenAsync(CancellationToken ct = default)
    {
        HttpResponseMessage r;
        try { r = await _http.PostAsync("api/system/commands/core/shutdown", null, ct); }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        { throw new AusschaltenAngehalten("OctoPrint hat das Herunterfahren nicht bestätigt. Die Steckdosen bleiben an.", ex); }
        using (r)
        {
            if (r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized) throw new AusschaltenAngehalten(RechtFehlt);
            if (!r.IsSuccessStatusCode) throw new AusschaltenAngehalten($"OctoPrint konnte den Pi nicht herunterfahren (Fehler {(int)r.StatusCode}). Die Steckdosen bleiben an.");
        }
    }

    private const string RechtFehlt = "Zum Herunterfahren fehlt in OctoPrint das Recht „System“. Gib es dem Benutzer, mit dem AshtaPrint verbunden ist: " +
        "OctoPrint-Einstellungen, „Zugangsbeschränkung“ (Access Control), Benutzer bearbeiten. Zum Ausschalten der Heizungen braucht er außerdem „Steuerung“ (Control).";

    private async Task<JsonDocument?> JsonAsync(string pfad, CancellationToken ct)
    {
        using var r = await _http.GetAsync(pfad, ct);
        if (r.StatusCode == HttpStatusCode.Conflict) return null;
        Pruefen(r);
        return JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
    }

    private static void Pruefen(HttpResponseMessage r)
    {
        if (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new UnauthorizedAccessException("OctoPrint lehnt den Zugriff ab. Der Schlüssel ist ungültig oder dem Benutzer fehlt ein Recht.");
        r.EnsureSuccessStatusCode();
    }

    private static JsonElement? Kind(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) ? v : null;
    private static string? Text(JsonElement? e, string name) =>
        Kind(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
    private static double? Zahl(JsonElement? e, string name) =>
        Kind(e, name) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;

    public void Dispose() { _http.Dispose(); _kamera.Dispose(); _hochladen.Dispose(); _anmeldung.Dispose(); }
}
