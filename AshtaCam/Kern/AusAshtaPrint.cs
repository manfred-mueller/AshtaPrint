using System.Text.Json;
using AshtaPrint.Kern;

namespace AshtaCam.Kern;

/// <summary>Liest Drehung, Zuschnitt und verdeckte Bereiche der Kameras aus den Einstellungen von AshtaPrint. Geändert wird dort nichts.</summary>
public sealed class AusAshtaPrint(string datei)
{
    private sealed record Eintrag(string? Adresse, string? Livebild, int Drehung, Bereich? Zuschnitt, List<Bereich>? Verdeckt);
    private sealed record Inhalt(List<Eintrag>? WeitereKameras);
    private DateTime _stand;
    private List<Eintrag> _liste = [];

    /// <summary>Die Kamera mit den Angaben aus AshtaPrint, oder null, wenn sie dort fehlt oder nicht eingestellt ist.</summary>
    public Kamera? Uebernehmen(Kamera k, IReadOnlyList<Kamera> alle)
    {
        if (k.Art == Art.usb || Rechner(k) is not { } rechner) return null;
        Lesen();
        var hier = _liste.Where(e => Rechner(e.Livebild) == rechner || Rechner(e.Adresse) == rechner).ToList();
        // Ein Rekorder zeigt unter einem Rechnernamen mehrere Kameras. Dann zählt nur dieselbe Adresse.
        var e = hier.FirstOrDefault(e => k.Art == Art.netz && string.Equals(e.Livebild?.Trim(), k.Adresse, StringComparison.OrdinalIgnoreCase))
            ?? (hier.Count == 1 && alle.Count(a => Rechner(a) == rechner) == 1 ? hier[0] : null);
        if (e is null) return null;
        var neu = k with { Drehung = e.Drehung & 3, Zuschnitt = Gueltig(e.Zuschnitt), Verdeckt = [.. (e.Verdeckt ?? []).Select(Gueltig).OfType<Bereich>()] };
        if (neu is { Drehung: 0, Zuschnitt: null, Verdeckt.Count: 0 }) return null;
        // Wer das Bild in AshtaCam schon gedreht hat, behält diese Drehung.
        if (k.Drehung != 0) while (neu.Drehung != (k.Drehung & 3)) neu = neu.Weitergedreht();
        return neu with { BildEingestellt = true };
    }

    public static Bereich? Gueltig(Bereich? b) => b is null ? null : Bereich.Aus(b.X, b.Y, b.X + b.Breite, b.Y + b.Hoehe);

    private static string? Rechner(Kamera k) => k.Art == Art.yi ? Rechner("http://" + k.Adresse) : k.Art == Art.netz ? Rechner(k.Adresse) : null;
    private static string? Rechner(string? adresse) => Uri.TryCreate(adresse?.Trim(), UriKind.Absolute, out var u) && u.Host.Length > 0 ? u.Host.ToLowerInvariant() : null;

    private void Lesen()
    {
        try
        {
            var stand = File.GetLastWriteTimeUtc(datei);
            if (stand == _stand) return;
            _liste = File.Exists(datei) ? JsonSerializer.Deserialize<Inhalt>(File.ReadAllText(datei))?.WeitereKameras ?? [] : [];
            _stand = stand;
        }
        // Wird gerade geschrieben oder ist beschädigt: Dann eben beim nächsten Mal.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
    }
}
