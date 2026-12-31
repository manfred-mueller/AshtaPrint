using System.IO.Compression;
using System.Text.Json;

namespace AshtaPrint.Kern;

public enum ErweiterungsStand { Fehlt, NachNeustart, Veraltet, Da }

/// <summary>Liest aus der Paketliste von Cura (packages.json), ob die Erweiterung von AshtaPrint installiert ist. Ändert dort nichts.</summary>
public static class CuraErweiterung
{
    private const string Kennung = "AshtaPrint";

    public static ErweiterungsStand Stand(string paketliste, Version mitgeliefert)
    {
        using var d = JsonDocument.Parse(paketliste);
        // Vorgemerktes führt Cura erst beim nächsten Start aus.
        if (Kind(Kind(d.RootElement, "to_install"), Kennung) is not null) return ErweiterungsStand.NachNeustart;
        if (Kind(d.RootElement, "to_remove") is { ValueKind: JsonValueKind.Array } weg &&
            weg.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.String && e.GetString() == Kennung)) return ErweiterungsStand.Fehlt;
        if (Kind(Kind(d.RootElement, "installed"), Kennung) is not { } da) return ErweiterungsStand.Fehlt;
        return PaketVersion(Kind(da, "package_info")) is { } v && v < mitgeliefert ? ErweiterungsStand.Veraltet : ErweiterungsStand.Da;
    }

    /// <summary>Sprache der Oberfläche aus cura.cfg, zum Beispiel „de_DE“. Null, wenn dort keine steht.</summary>
    public static string? Sprache(IEnumerable<string> cfg)
    {
        bool allgemein = false;
        foreach (var z in cfg)
        {
            if (z.StartsWith('[')) allgemein = z.Trim() == "[general]";
            else if (allgemein && z.Split('=', 2) is [var name, var wert] && name.Trim() == "language") return wert.Trim() is { Length: > 0 } w and not "default" ? w : null;
        }
        return null;
    }

    /// <summary>Version einer .curapackage-Datei.</summary>
    public static Version? VersionLesen(Stream paket)
    {
        using var zip = new ZipArchive(paket, ZipArchiveMode.Read);
        using var s = zip.GetEntry("package.json")?.Open();
        if (s is null) return null;
        using var d = JsonDocument.Parse(s);
        return PaketVersion(d.RootElement);
    }

    private static Version? PaketVersion(JsonElement? info) =>
        Kind(info, "package_version") is { ValueKind: JsonValueKind.String } t && Version.TryParse(t.GetString(), out var v) ? v : null;
    private static JsonElement? Kind(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) ? v : null;
}
