using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace AshtaPrint.Kern;

/// <summary>Google Gemini über die Interactions API (https://ai.google.dev/api/interactions-api).</summary>
public sealed class GeminiAnbieter : IKiAnbieter, IDisposable
{
    public const string StandardModell = "gemini-3.5-flash-lite";
    private static readonly Uri Adresse = new("https://generativelanguage.googleapis.com/v1/interactions");
    private readonly HttpClient _http;
    private readonly string _modell, _schluessel;

    public GeminiAnbieter(string schluessel, string modell = StandardModell, HttpMessageHandler? handler = null)
    {
        _schluessel = schluessel;
        _modell = modell;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(90);
    }

    public string Name => "Gemini";

    public async Task<KiAntwort> FragenAsync(KiFrage frage, CancellationToken ct = default)
    {
        var eingabe = new List<object> { new { type = "text", text = frage.Text } };
        if (frage.BildJpeg is { } bild)
            eingabe.Add(new { type = "image", mime_type = "image/jpeg", data = Convert.ToBase64String(bild) });

        using var anfrage = new HttpRequestMessage(HttpMethod.Post, Adresse)
        {
            Content = JsonContent.Create(new
            {
                model = _modell,
                system_instruction = KiTexte.Rolle,
                input = eingabe,
                store = false,   // nicht bei Google für späteres Abrufen ablegen
                generation_config = new { max_output_tokens = 4096, thinking_level = "medium" },
                response_format = new { type = "text", mime_type = "application/json", schema = Schema() },
            }),
        };
        // Als Kopfzeile, nicht in der Adresse: So taucht der Schlüssel in keinem Protokoll auf.
        anfrage.Headers.Add("x-goog-api-key", _schluessel);

        try
        {
            using var r = await _http.SendAsync(anfrage, ct);
            var text = await r.Content.ReadAsStringAsync(ct);
            if (!r.IsSuccessStatusCode) throw Fehler(r.StatusCode, text);
            return Lesen(text);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested) { throw new KiFehler("Gemini hat nicht rechtzeitig geantwortet. Versuch es bitte noch einmal.", ex); }
        catch (HttpRequestException ex) { throw new KiFehler("Gemini ist nicht erreichbar. Besteht eine Internetverbindung?", ex); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        { throw new KiFehler("Die Antwort von Gemini war nicht lesbar. Versuch es bitte noch einmal.", ex); }
    }

    private static object Schema()
    {
        static object Liste(string d) => new { type = "array", maxItems = 3, items = new { type = "string" }, description = d };
        return new
        {
            type = "object",
            properties = new
            {
                sicher = Liste("Sicher erkennbare Druckfehler"),
                vielleicht = Liste("Nur vermutete Druckfehler"),
                nicht_erkennbar = Liste("Wichtiges, das auf dem Foto nicht zu sehen ist"),
                vorschlag = new { type = "string", description = "Die eine Änderung in einem Satz" },
                begruendung = new { type = "string" },
                nachteil = new { type = "string", description = "Wichtigster Nachteil oder Aufwand der Änderung, ein kurzer Satz" },
                bruch = new { type = "boolean", description = "true, wenn laut Foto oder Frage etwas gebrochen ist oder sich Schichten trennen" },
                einstellung = new { type = "string", @enum = KiTexte.Einstellungen },
                neuer_wert = new { type = new[] { "number", "null" }, description = "Neuer absoluter Wert in °C, %, mm oder mm/s, sonst null" },
            },
            required = new[] { "sicher", "vielleicht", "nicht_erkennbar", "vorschlag", "begruendung", "nachteil", "bruch", "einstellung", "neuer_wert" },
        };
    }

    private static KiAntwort Lesen(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var w = doc.RootElement;
        if (w.TryGetProperty("status", out var status) && status.GetString() is { } s && s != "completed")
            throw new KiFehler("Gemini hat keine vollständige Antwort geliefert. Versuch es bitte noch einmal.");

        // Neben der Antwort können Schritte mit Überlegungen des Modells dabei sein.
        var text = string.Concat(w.GetProperty("steps").EnumerateArray()
            .Where(x => x.GetProperty("type").GetString() == "model_output" && x.TryGetProperty("content", out _))
            .SelectMany(x => x.GetProperty("content").EnumerateArray())
            .Where(c => c.GetProperty("type").GetString() == "text")
            .Select(c => c.GetProperty("text").GetString()));

        using var antwort = JsonDocument.Parse(text);
        var a = antwort.RootElement;
        string T(string n) => a.GetProperty(n).GetString()?.Trim() ?? "";
        List<string> L(string n) => [.. a.GetProperty(n).EnumerateArray().Select(x => x.GetString()?.Trim() ?? "").Where(x => x.Length > 0)];
        var vorschlag = T("vorschlag");
        if (vorschlag.Length == 0) throw new JsonException("Vorschlag fehlt");
        return new KiAntwort(vorschlag, T("begruendung"), T("einstellung"),
            a.TryGetProperty("neuer_wert", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null,
            L("sicher"), L("vielleicht"), L("nicht_erkennbar"),
            a.TryGetProperty("nachteil", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()!.Trim() : "",
            a.TryGetProperty("bruch", out var b) && b.ValueKind == JsonValueKind.True);
    }

    private static KiFehler Fehler(HttpStatusCode code, string text)
    {
        string? meldung = null;
        try
        {
            using var doc = JsonDocument.Parse(text);
            var e = doc.RootElement;
            if (e.ValueKind == JsonValueKind.Array && e.GetArrayLength() > 0) e = e[0];   // kommt in beiden Formen vor
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("error", out var f) && f.ValueKind == JsonValueKind.Object
                && f.TryGetProperty("message", out var m)) meldung = m.GetString();
        }
        catch (JsonException) { }

        if (meldung?.Contains("API key", StringComparison.OrdinalIgnoreCase) == true || code is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return new KiFehler("Gemini lehnt den Schlüssel ab. Bitte prüfe ihn unter „Schlüssel …“.");
        if (code == HttpStatusCode.TooManyRequests)
            return new KiFehler("Das Gemini-Kontingent ist gerade aufgebraucht. Warte eine Minute. Hilft das nicht, ist das Tageskontingent leer.");
        if ((int)code >= 500)
            return new KiFehler("Gemini hat gerade eine Störung. Versuch es bitte später noch einmal.");
        if (meldung?.Contains("location is not supported", StringComparison.OrdinalIgnoreCase) == true)
            return new KiFehler("Google bietet Gemini in deinem Land oder über diese Internetverbindung nicht an.");
        if (code == HttpStatusCode.NotFound)
            return new KiFehler("Google kennt das KI-Modell nicht mehr, das AshtaPrint benutzt. Vielleicht gibt es schon eine neuere Fassung von AshtaPrint.");
        if (code == HttpStatusCode.RequestEntityTooLarge)
            return new KiFehler("Die Anfrage ist für Gemini zu groß. Versuch es mit einem kleineren Foto.");
        return new KiFehler($"Gemini meldet einen Fehler ({(int)code}).{(meldung is null ? "" : $" Im Original: „{meldung}“")}");
    }

    public void Dispose() => _http.Dispose();
}
