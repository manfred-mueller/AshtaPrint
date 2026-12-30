using System.Net;
using System.Text.Json;

namespace AshtaPrint.Kern;

/// <summary>Eine schaltbare Dose. Name ist leer, wenn in der Shelly keiner eingetragen ist.</summary>
public sealed record Steckdose(int Nummer, string Name, bool An)
{
    public override string ToString() => $"{(Name.Length > 0 ? Name : $"Steckdose {Nummer + 1}")} ({(An ? "an" : "aus")})";
}

/// <summary>
/// Shelly-Steckdose oder -Leiste ab der zweiten Generation, direkt im Heimnetz ohne Cloud.
/// Beschreibung der Schnittstelle: https://shelly-api-docs.shelly.cloud/gen2/
/// </summary>
public sealed class Shelly : IDisposable
{
    private readonly HttpClient _http;

    /// <param name="passwort">Leer, wenn in der Shelly keines eingestellt ist.</param>
    public Shelly(string adresse, string passwort = "", HttpMessageHandler? handler = null)
    {
        var basis = Adresse(adresse);
        var h = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
        // Der Benutzer heißt bei Shelly immer „admin“. Digest schickt das Passwort nie im Klartext.
        if (passwort.Length > 0) h.Credentials = new CredentialCache { { basis, "Digest", new NetworkCredential("admin", passwort) } };
        _http = new HttpClient(handler ?? h) { BaseAddress = basis, Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = 1024 * 1024 };
    }

    public static Uri Adresse(string eingabe)
    {
        var t = eingabe.Trim();
        if (!t.Contains("://")) t = "http://" + t;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.Host.Length == 0 || u.UserInfo.Length > 0)
            throw new ArgumentException("Die Adresse der Shelly ist ungültig. Sie sieht zum Beispiel so aus: 192.168.178.70");
        return new Uri(u.GetLeftPart(UriPartial.Authority) + "/");
    }

    /// <summary>Feste Kennung des Geräts. Sie geht auch ohne Passwort.</summary>
    public async Task<string> KennungAsync(CancellationToken ct = default)
    {
        using var d = await HoleAsync("shelly", ct);
        var e = d.RootElement;
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("gen", out var g) && g.TryGetInt32(out int gen) && gen >= 2
            && e.TryGetProperty("id", out var id) && id.GetString() is { Length: > 0 } k) return k;
        throw new InvalidOperationException(e.ValueKind == JsonValueKind.Object && e.TryGetProperty("type", out _)
            ? "Das ist eine Shelly der ersten Generation. AshtaPrint kann nur neuere Geräte schalten (Plus, Pro, Gen3, Gen4)."
            : "Unter dieser Adresse antwortet keine Shelly.");
    }

    public async Task<IReadOnlyList<Steckdose>> SteckdosenAsync(CancellationToken ct = default)
    {
        using var namen = await HoleAsync("rpc/Shelly.GetConfig", ct);
        using var stand = await HoleAsync("rpc/Shelly.GetStatus", ct);
        var liste = new List<Steckdose>();
        foreach (var p in stand.RootElement.EnumerateObject())
        {
            if (!p.Name.StartsWith("switch:") || !int.TryParse(p.Name[7..], out int n)) continue;
            var name = namen.RootElement.TryGetProperty(p.Name, out var c) && c.TryGetProperty("name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
            liste.Add(new(n, name, p.Value.TryGetProperty("output", out var o) && o.ValueKind == JsonValueKind.True));
        }
        return liste.Count > 0 ? [.. liste.OrderBy(s => s.Nummer)] : throw new InvalidOperationException("Diese Shelly hat keine schaltbare Steckdose.");
    }

    /// <summary>Schaltet aus und fragt nach, ob es geklappt hat.</summary>
    public async Task<bool> AusAsync(int nummer, CancellationToken ct = default)
    {
        using (await HoleAsync($"rpc/Switch.Set?id={nummer}&on=false", ct)) { }
        using var d = await HoleAsync($"rpc/Switch.GetStatus?id={nummer}", ct);
        return d.RootElement.TryGetProperty("output", out var o) && o.ValueKind == JsonValueKind.False;
    }

    private async Task<JsonDocument> HoleAsync(string pfad, CancellationToken ct)
    {
        try
        {
            using var r = await _http.GetAsync(pfad, ct);
            if (r.StatusCode == HttpStatusCode.Unauthorized) throw new UnauthorizedAccessException("Die Shelly lehnt das Passwort ab oder verlangt eines.");
            if (r.StatusCode == HttpStatusCode.TooManyRequests) throw new UnauthorizedAccessException("Die Shelly sperrt gerade nach zu vielen falschen Passwörtern. Warte ein paar Minuten.");
            if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"Die Shelly antwortet mit Fehler {(int)r.StatusCode}.");
            return JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        }
        catch (JsonException ex) { throw new InvalidOperationException("Unter dieser Adresse antwortet keine Shelly.", ex); }
        catch (HttpRequestException ex) { throw new NichtErreichbar(ex); }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested) { throw new NichtErreichbar(ex); }
    }

    public sealed class NichtErreichbar(Exception grund) : Exception("Die Shelly ist nicht erreichbar. Ist sie eingesteckt und im selben Netz?", grund);

    public void Dispose() => _http.Dispose();
}
