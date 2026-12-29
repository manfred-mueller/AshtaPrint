using System.Text.Json;

namespace AshtaPrint.Kern;

/// <summary>Wo OctoPrint ein Einzelbild der Kamera holt und wie es gedreht werden muss. Mehrere Adressen werden der Reihe nach versucht.</summary>
public sealed record Kamera(IReadOnlyList<Uri> Adressen, bool SpiegelnH, bool SpiegelnV, bool Drehen90)
{
    private const string OctoPiPfad = "/webcam/?action=snapshot";

    /// <summary>Mögliche Adressen des Livebilds, ebenfalls der Reihe nach.</summary>
    public IReadOnlyList<Uri> Stroeme { get; init; } = [];

    /// <summary>Wertet den Abschnitt „webcam“ aus /api/settings aus. Versteht auch ältere Versionen ohne Kameraliste.</summary>
    public static Kamera Aus(JsonElement webcam, Uri basis)
    {
        var alle = webcam.TryGetProperty("webcams", out var w) && w.ValueKind == JsonValueKind.Array ? w.EnumerateArray().ToList() : [];
        JsonElement? Benannt(string feld) => Text(webcam, feld) is { } name && alle.Where(k => Text(k, "name") == name).ToList() is [var k, ..] ? k : null;
        var kamera = Benannt("snapshotWebcam") ?? Benannt("defaultWebcam") ?? (alle.Count > 0 ? alle[0] : webcam);
        JsonElement? alt = kamera.TryGetProperty("compat", out var c) && c.ValueKind == JsonValueKind.Object ? c : null;

        var bild = alt is { } a ? Text(a, "snapshot") : Text(webcam, "snapshotUrl");
        var strom = alt is { } b ? Text(b, "stream") : Text(webcam, "streamUrl");
        return new(Kandidaten(basis, bild, strom), Ja(kamera, "flipH"), Ja(kamera, "flipV"), Ja(kamera, "rotate90")) { Stroeme = Stromkandidaten(basis, strom) };
    }

    /// <summary>
    /// Die eingetragene Adresse gilt aus Sicht des Pi und lautet dort meist 127.0.0.1. Vom PC aus führt der Weg
    /// bei OctoPi über „/webcam/“, sonst oft über denselben Port am Pi.
    /// </summary>
    public static IReadOnlyList<Uri> Kandidaten(Uri basis, string? bild, string? strom)
    {
        var liste = new List<Uri>();
        void Add(Uri? u) { if (u?.Scheme is ("http" or "https") && !liste.Contains(u)) liste.Add(u); }

        if (!string.IsNullOrWhiteSpace(bild) && Uri.TryCreate(basis, bild.Trim(), out var u) && u.Scheme is ("http" or "https"))
        {
            if (u.IsLoopback && !basis.IsLoopback)
            {
                Add(new Uri(basis, "/webcam" + u.PathAndQuery));
                Add(new UriBuilder(u) { Host = basis.Host }.Uri);
            }
            else Add(u);
        }
        if (strom?.Contains("action=stream") == true && Uri.TryCreate(basis, strom.Trim().Replace("action=stream", "action=snapshot"), out var s) && (!s.IsLoopback || basis.IsLoopback)) Add(s);
        Add(new Uri(basis, OctoPiPfad));
        return liste;
    }

    /// <summary>Das Livebild lädt sonst der Browser am PC, die Adresse stimmt deshalb meist schon. Nur http, andere Verfahren wie WebRTC gehen hier nicht.</summary>
    public static IReadOnlyList<Uri> Stromkandidaten(Uri basis, string? strom)
    {
        var liste = new List<Uri>();
        if (!string.IsNullOrWhiteSpace(strom) && Uri.TryCreate(basis, strom.Trim(), out var u) && u.Scheme is ("http" or "https"))
            liste.Add(u.IsLoopback && !basis.IsLoopback ? new UriBuilder(u) { Host = basis.Host }.Uri : u);
        var octopi = new Uri(basis, "/webcam/?action=stream");
        if (!liste.Contains(octopi)) liste.Add(octopi);
        return liste;
    }

    /// <summary>JPEG oder PNG? Statt des Bildes kommt sonst manchmal eine Fehlerseite.</summary>
    public static bool IstBild(byte[] b) => b is [0xFF, 0xD8, 0xFF, ..] or [0x89, 0x50, 0x4E, 0x47, ..];

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } t ? t : null;
    private static bool Ja(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
