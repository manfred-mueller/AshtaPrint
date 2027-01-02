using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AshtaCam.Kern;

public sealed record Zugang(string Benutzer, string Passwort);

/// <summary>Spricht mit der Weboberfläche von yi-hack-MStar (cgi-bin).</summary>
public static partial class YiHack
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        UseProxy = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(4), PooledConnectionLifetime = TimeSpan.FromSeconds(1),
    }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 1024 * 1024 };

    public static Task<Dictionary<string, string>> StatusAsync(string rechner, Zugang z, CancellationToken ct) => LesenAsync(rechner, "status.json", z, ct);
    public static Task<Dictionary<string, string>> KonfigAsync(string rechner, string teil, Zugang z, CancellationToken ct) => LesenAsync(rechner, "get_configs.sh?conf=" + teil, z, ct);

    /// <summary>Ob unter der Adresse wirklich yi-hack für MStar antwortet. Andere Fassungen haben andere Befehle.</summary>
    public static bool IstYiHack(IReadOnlyDictionary<string, string> status) => status.GetValueOrDefault("name") == "yi-hack-mstar";

    public static async Task SchaltenAsync(string rechner, string schluessel, string wert, Zugang z, CancellationToken ct) =>
        Pruefen(await LesenAsync(rechner, $"camera_settings.sh?{schluessel}={wert}", z, ct, 15));

    /// <summary>Schreibt Einstellungen und liest sie zur Kontrolle zurück. Nicht genannte Werte bleiben auf der Kamera, wie sie sind.</summary>
    public static async Task EinrichtenAsync(string rechner, IReadOnlyDictionary<string, string> werte, Zugang z, CancellationToken ct)
    {
        using var inhalt = new StringContent(JsonSerializer.Serialize(werte, OhneUmschreiben) + "\n", Encoding.UTF8, "application/json");
        Pruefen(Zerlegen(await SendenAsync(HttpMethod.Post, rechner, "set_configs.sh?conf=system", inhalt, z, ct, 30)));
        var da = await KonfigAsync(rechner, "system", z, ct);
        if (werte.Any(w => da.GetValueOrDefault(w.Key) != w.Value)) throw new Meldung("nicht alles übernommen");
    }

    /// <summary>Die Kamera bestätigt den Neustart nicht immer, weil sie dabei ihren Webserver beendet.</summary>
    public static async Task NeustartAsync(string rechner, Zugang z, CancellationToken ct)
    {
        try { await SendenAsync(HttpMethod.Get, rechner, "reboot.sh", null, z, ct); }
        catch (Abgebrochen) { }
    }

    private static async Task<Dictionary<string, string>> LesenAsync(string rechner, string was, Zugang z, CancellationToken ct, int sekunden = 10) =>
        Zerlegen(await SendenAsync(HttpMethod.Get, rechner, was, null, z, ct, sekunden));

    private static async Task<string> SendenAsync(HttpMethod art, string rechner, string was, HttpContent? inhalt, Zugang z, CancellationToken ct, int sekunden = 10)
    {
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
        frist.CancelAfter(TimeSpan.FromSeconds(sekunden));
        using var a = new HttpRequestMessage(art, $"http://{rechner}/cgi-bin/{was}") { Content = inhalt };
        a.Headers.ConnectionClose = true;
        if (z.Benutzer.Length > 0)
            a.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(z.Benutzer + ":" + z.Passwort)));
        try
        {
            using var r = await Http.SendAsync(a, frist.Token);
            if (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new AnmeldungNoetig(z.Benutzer.Length > 0 ? "Benutzername oder Passwort stimmt nicht" : "Passwort nötig");
            if (!r.IsSuccessStatusCode) throw new Meldung($"Die Kamera antwortet mit Fehler {(int)r.StatusCode}");
            return await r.Content.ReadAsStringAsync(frist.Token);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ResponseEnded or HttpRequestError.InvalidResponse
            || (ex.HttpRequestError == HttpRequestError.Unknown && ex.InnerException is IOException))
        { throw new Abgebrochen(ex); }
        catch (HttpRequestException ex) { throw new Meldung("nicht erreichbar", ex); }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested) { throw new Meldung("keine Antwort", ex); }
    }

    /// <summary>yi-hack setzt sein JSON mit sed zusammen, daher nachsichtig lesen.</summary>
    internal static Dictionary<string, string> Zerlegen(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json.Trim(), new JsonDocumentOptions { AllowTrailingCommas = true });
            if (d.RootElement.ValueKind != JsonValueKind.Object) throw new Meldung("unverständliche Antwort");
            var w = new Dictionary<string, string>();
            foreach (var p in d.RootElement.EnumerateObject()) w[p.Name] = p.Value.ToString();
            return w;
        }
        catch (JsonException ex)
        {
            // Ein Sonderzeichen in einem einzigen Wert, etwa der Seriennummer, soll nicht die ganze Kamera unbrauchbar machen.
            var w = new Dictionary<string, string>();
            foreach (Match z in Zeile().Matches(json)) w[z.Groups[1].Value] = z.Groups[2].Value.Replace("\\\"", "\"").Replace("\\\\", "\\");
            return w.Count > 0 ? w : throw new Meldung("unverständliche Antwort", ex);
        }
    }

    [GeneratedRegex("^\\s*\"([A-Za-z0-9_]+)\"\\s*:\\s*\"(.*)\"\\s*,?\\s*$", RegexOptions.Multiline)]
    private static partial Regex Zeile();

    private static void Pruefen(Dictionary<string, string> antwort)
    {
        if (antwort.GetValueOrDefault("error") != "false") throw new Meldung("von der Kamera abgelehnt");
    }

    // Die Kamera versteht keine \u-Schreibweise, zum Beispiel für das Pluszeichen.
    private static readonly JsonSerializerOptions OhneUmschreiben = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed class Abgebrochen(Exception grund) : Meldung("Verbindung abgebrochen", grund);
}

/// <summary>Was sich an allen yi-hack-Kameras gemeinsam einrichten lässt.</summary>
public sealed record Einrichtung(string? Zone, bool? Cloud, bool? SdOhneCloud, string? Benutzer, string? Passwort, bool? TelnetFtp)
{
    /// <summary>Zeitzonen in der Schreibweise der Kamera, mit Umstellung auf Sommerzeit.</summary>
    public static IReadOnlyDictionary<string, string> Zonen { get; } = new Dictionary<string, string>
    {
        ["Deutschland, Österreich, Schweiz"] = "CET-1CEST,M3.5.0,M10.5.0/3",
        ["Großbritannien, Irland, Portugal"] = "GMT0BST,M3.5.0/1,M10.5.0",
        ["Finnland, Griechenland"] = "EET-2EEST,M3.5.0/3,M10.5.0/4",
    };

    public Dictionary<string, string> Werte()
    {
        static string Ja(bool b) => b ? "yes" : "no";
        var w = new Dictionary<string, string>();
        if (Zone is not null)
        {
            w["TIMEZONE"] = Zonen.GetValueOrDefault(Zone) ?? throw new Meldung("Diese Zeitzone kennt AshtaCam nicht.");
            w["NTPD"] = "yes";
        }
        if (Cloud is { } c)
        {
            w["DISABLE_CLOUD"] = Ja(!c);
            if (!c) w["NTPD"] = "yes";   // ohne Cloud stellt sonst niemand die Uhr
        }
        if (SdOhneCloud is { } s) w["REC_WITHOUT_CLOUD"] = Ja(s);
        if (TelnetFtp is { } t) w["TELNETD"] = w["FTPD"] = Ja(t);
        if (Benutzer is not null || Passwort is not null)
        {
            // Dieselben Zeichen landen bei yi-hack in einer Shell, in Adressen und in Konfigurationsdateien.
            if (!Erlaubt(Benutzer) || !Erlaubt(Passwort))
                throw new Meldung("Benutzername und Passwort: bitte nur Buchstaben ohne Umlaute, Ziffern, Punkt, Binde- und Unterstrich.");
            (w["USERNAME"], w["PASSWORD"]) = (Benutzer!, Passwort!);
        }
        return w.Count > 0 ? w : throw new Meldung("Es ist nichts angehakt.");
    }

    private static bool Erlaubt(string? t) => t is { Length: > 0 and <= 60 } && t.All(z => char.IsAsciiLetterOrDigit(z) || z is '.' or '-' or '_');
}
