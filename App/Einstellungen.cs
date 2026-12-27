using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>
/// Einstellungen unter %LocalAppData%\AshtaPrint\einstellungen.json. Filamente und
/// Druckergrenzen lassen sich dort von Hand anpassen.
/// </summary>
internal sealed class Einstellungen
{
    public string Adresse { get; set; } = "http://octopi.local";
    /// <summary>Mit DPAPI verschlüsselt (Verfahren wie ProxyCredentialProtector in Wrok).</summary>
    public string SchluesselGeschuetzt { get; set; } = "";
    public string LetztesFilament { get; set; } = "PETG";
    public List<Filament> Filamente { get; set; } = Filament.Vorgaben();
    public Drucker Drucker { get; set; } = Drucker.Ender3Pro;

    public static string Ordner { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AshtaPrint");
    private static string Datei => Path.Combine(Ordner, "einstellungen.json");
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    private static readonly byte[] Kennung = Encoding.UTF8.GetBytes("AshtaPrint.OctoPrint.v1");

    /// <summary>Wirft bei einer beschädigten Datei, statt sie stillschweigend zu ersetzen.</summary>
    public static Einstellungen Laden()
    {
        if (!File.Exists(Datei)) return new();
        var e = JsonSerializer.Deserialize<Einstellungen>(File.ReadAllText(Datei)) ?? new();
        if (e.Filamente.Count == 0) e.Filamente = Filament.Vorgaben();
        return e;
    }

    public void Speichern()
    {
        Directory.CreateDirectory(Ordner);
        var neu = Datei + ".neu";
        File.WriteAllText(neu, JsonSerializer.Serialize(this, Format));
        File.Move(neu, Datei, overwrite: true);
    }

    public void SetzeSchluessel(string klartext) => SchluesselGeschuetzt = Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(klartext), Kennung, DataProtectionScope.CurrentUser));

    /// <summary>Null, wenn kein Schlüssel da ist oder er zu einem anderen Windows-Konto gehört.</summary>
    public string? Schluessel()
    {
        if (SchluesselGeschuetzt.Length == 0) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(SchluesselGeschuetzt), Kennung, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }
}
