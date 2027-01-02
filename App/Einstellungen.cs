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
    public string KiSchluesselGeschuetzt { get; set; } = "";
    public string KiModell { get; set; } = GeminiAnbieter.StandardModell;
    /// <summary>„Beim Start nicht mehr zeigen“ in der Einrichtungshilfe.</summary>
    public bool EinrichtungAusgeblendet { get; set; }
    /// <summary>„Nicht mehr anbieten“ im Reiter „AshtaCam“. Ist AshtaCam eingerichtet, erscheint er trotzdem.</summary>
    public bool AshtaCamAusgeblendet { get; set; }
    /// <summary>Im Tab „Kameras“ war zuletzt AshtaCam offen.</summary>
    public bool AshtaCamGewaehlt { get; set; }
    public string LetztesFilament { get; set; } = "PETG";
    public List<Filament> Filamente { get; set; } = Filament.Vorgaben();
    public Drucker Drucker { get; set; } = Drucker.Ender3Pro;
    public Drucker? EigenerDrucker { get; set; }
    /// <summary>Gewicht der leeren Spule für den Startcheck.</summary>
    public int SpuleGramm { get; set; } = 250;
    /// <summary>Bewertete Drucke aus dem Tagebuch an die KI mitsenden.</summary>
    public bool KiErfahrungen { get; set; }
    /// <summary>Drehung, Zuschnitt und verdeckte Bereiche der Kamera aus OctoPrint.</summary>
    public KameraEinstellung OctoPrintKamera { get; set; } = KameraEinstellung.OctoPrint;
    public List<KameraEinstellung> WeitereKameras { get; set; } = [];
    public string LetzteKamera { get; set; } = KameraEinstellung.OctoPrintId;
    /// <summary>Kennungen der Kameras, die der Tab „Kameras“ zeigt. Null, solange nichts ausgewählt wurde.</summary>
    public List<string>? KamerasImTab { get; set; }

    /// <summary>Reihenfolge im Tab „Kameras“: erst die eigenen, dann die OctoPrint-Kamera.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<KameraEinstellung> KamerasFuerTab => [.. WeitereKameras, OctoPrintKamera];
    /// <summary>Ohne eigene Auswahl die ersten zwei, die ein Livebild haben.</summary>
    public IReadOnlyList<KameraEinstellung> GezeigteKameras()
    {
        var mitLivebild = KamerasFuerTab.Where(k => k.HatLivebild);
        return [.. KamerasImTab is { } wahl ? mitLivebild.Where(k => wahl.Contains(k.Id)) : mitLivebild.Take(2)];
    }

    /// <summary>Shelly für „Alles ausschalten“. Leere Adresse: Es wird nur der Pi heruntergefahren.</summary>
    public SteckdosenEinstellung Steckdosen { get; set; } = new();

    /// <summary>Aufbau der Datei. Fehlt die Angabe, stammt sie aus 0.5 oder früher.</summary>
    public int Stand { get; set; }

    public static string Ordner { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AshtaPrint");
    private static string Datei => Path.Combine(Ordner, "einstellungen.json");
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    private static readonly byte[] KennungOctoPrint = Encoding.UTF8.GetBytes("AshtaPrint.OctoPrint.v1");
    private static readonly byte[] KennungKi = Encoding.UTF8.GetBytes("AshtaPrint.Ki.v1");

    private static readonly byte[] KennungShelly = Encoding.UTF8.GetBytes("AshtaPrint.Shelly.v1");
    private static readonly byte[] KennungKamera = Encoding.UTF8.GetBytes("AshtaPrint.Kamera.v1");

    /// <summary>Wirft bei einer beschädigten Datei, statt sie stillschweigend zu ersetzen.</summary>
    public static Einstellungen Laden()
    {
        if (!File.Exists(Datei)) return new() { Stand = 2 };
        var e = JsonSerializer.Deserialize<Einstellungen>(File.ReadAllText(Datei)) ?? new();
        if (e.Filamente.Count == 0) e.Filamente = Filament.Vorgaben();
        if (e.Stand < 2)
        {
            e.Filamente = Filament.Ergaenzt(e.Filamente);
            e.Drucker = Drucker.Zugeordnet(e.Drucker);
            if (!Drucker.Vorgaben.Contains(e.Drucker)) e.EigenerDrucker = e.Drucker;
            e.Stand = 2;
        }
        return e;
    }

    public void Speichern()
    {
        Directory.CreateDirectory(Ordner);
        var neu = Datei + ".neu";
        File.WriteAllText(neu, JsonSerializer.Serialize(this, Format));
        File.Move(neu, Datei, overwrite: true);
    }

    public void SetzeSchluessel(string klartext) => SchluesselGeschuetzt = Schuetzen(klartext, KennungOctoPrint);
    public void SetzeKiSchluessel(string klartext) => KiSchluesselGeschuetzt = Schuetzen(klartext, KennungKi);

    /// <summary>Null, wenn kein Schlüssel da ist oder er zu einem anderen Windows-Konto gehört.</summary>
    public string? Schluessel() => Oeffnen(SchluesselGeschuetzt, KennungOctoPrint);
    public string? KiSchluessel() => Oeffnen(KiSchluesselGeschuetzt, KennungKi);

    public static string ShellySchuetzen(string klartext) => klartext.Length == 0 ? "" : Schuetzen(klartext, KennungShelly);
    /// <summary>Null, wenn ein Passwort da ist, aber zu einem anderen Windows-Konto gehört.</summary>
    public static string? ShellyOeffnen(string geschuetzt) => geschuetzt.Length == 0 ? "" : Oeffnen(geschuetzt, KennungShelly);

    public static string PasswortSchuetzen(string klartext) => klartext.Length == 0 ? "" : Schuetzen(klartext, KennungKamera);
    /// <summary>Null, wenn ein Passwort da ist, aber zu einem anderen Windows-Konto gehört.</summary>
    public static string? PasswortOeffnen(string geschuetzt) => geschuetzt.Length == 0 ? "" : Oeffnen(geschuetzt, KennungKamera);

    private static string Schuetzen(string klartext, byte[] kennung) => Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(klartext), kennung, DataProtectionScope.CurrentUser));

    private static string? Oeffnen(string geschuetzt, byte[] kennung)
    {
        if (geschuetzt.Length == 0) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(geschuetzt), kennung, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }
}

/// <summary>Welche Dosen welcher Shelly „Alles ausschalten“ schaltet.</summary>
internal sealed record SteckdosenEinstellung
{
    public string Adresse { get; init; } = "";
    public string PasswortGeschuetzt { get; init; } = "";
    /// <summary>Kennung des Geräts beim Einrichten. Vor dem Schalten wird sie verglichen.</summary>
    public string Kennung { get; init; } = "";
    public IReadOnlyList<int> Nummern { get; init; } = [];
    /// <summary>Beschriftung für die Rückfrage, passend zu Nummern.</summary>
    public IReadOnlyList<string> Namen { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public bool Schaltet => Adresse.Length > 0 && Nummern.Count > 0;
}
