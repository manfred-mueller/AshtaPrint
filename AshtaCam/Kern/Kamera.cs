using System.Text.Json;
using System.Text.Json.Serialization;
using AshtaPrint.Kern;

namespace AshtaCam.Kern;

/// <summary>yi: volle Steuerung über yi-hack. netz: nur Livebild. usb: Webcam, um deren Bild sich die Oberfläche selbst kümmert.</summary>
public enum Art { yi, netz, usb }

public sealed record Kamera
{
    public string Id { get; init; } = "k" + Guid.NewGuid().ToString("N")[..12];
    public string Name { get; init; } = "";
    [JsonConverter(typeof(JsonStringEnumConverter<Art>))] public Art Art { get; init; }
    /// <summary>yi: Rechner, bei Bedarf mit Port. netz: Adresse des Livebilds ohne Zugangsdaten. usb: Name der Webcam.</summary>
    public string Adresse { get; init; } = "";
    /// <summary>netz: kleineres Bild für die Übersicht, falls die Kamera eines nennt.</summary>
    public string AdresseKlein { get; init; } = "";
    public int RtspPort { get; init; } = 554;
    /// <summary>Vierteldrehungen im Uhrzeigersinn, nur für Anzeige und Einzelbild. Zählt wie in AshtaPrint.</summary>
    public int Drehung { get; init; }
    /// <summary>Was vom gedrehten Bild zu sehen ist. Null ist das ganze Bild.</summary>
    public Bereich? Zuschnitt { get; init; }
    /// <summary>Schwarze Stellen im gedrehten Bild.</summary>
    public IReadOnlyList<Bereich> Verdeckt { get; init; } = [];
    /// <summary>Drehung und Bereiche stehen fest: hier eingestellt oder schon aus AshtaPrint übernommen.</summary>
    public bool BildEingestellt { get; init; }
    public string Benutzer { get; init; } = "";
    public string PasswortGeschuetzt { get; init; } = "";
    /// <summary>Zugang, der schon auf der Kamera steht, aber erst nach ihrem Neustart gilt.</summary>
    public string BenutzerNeu { get; init; } = "";
    public string PasswortNeuGeschuetzt { get; init; } = "";

    /// <summary>Dreht das Bild weiter. Zuschnitt und verdeckte Bereiche bleiben an derselben Stelle im Motiv.</summary>
    public Kamera Weitergedreht() => this with { Drehung = (Drehung + 1) & 3, Zuschnitt = Zuschnitt?.Gedreht(), Verdeckt = [.. Verdeckt.Select(b => b.Gedreht())] };
}

/// <summary>Verschlüsselt Passwörter für die Ablage. Unter Windows per DPAPI, siehe App/Schutz.cs.</summary>
public interface ISchutz
{
    string Schuetzen(string klartext);
    /// <summary>Null, wenn sich das Passwort mit diesem Windows-Konto nicht lesen lässt.</summary>
    string? Oeffnen(string geschuetzt);
}

/// <summary>Die Kameraliste in einer Datei. AshtaCam und der Tab in AshtaPrint benutzen dieselbe, auch gleichzeitig.</summary>
public sealed class Ablage(string datei)
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    private readonly Lock _schloss = new();
    private DateTime _stand;
    private IReadOnlyList<Kamera> _liste = [];

    public string Ordner => Path.GetDirectoryName(datei)!;

    /// <summary>Liest neu, falls das andere Programm die Datei geändert hat. Wirft bei einer beschädigten Datei, statt sie zu ersetzen.</summary>
    public IReadOnlyList<Kamera> Liste()
    {
        lock (_schloss)
        {
            if (!File.Exists(datei)) return _liste = [];
            var stand = File.GetLastWriteTimeUtc(datei);
            if (stand == _stand) return _liste;
            var inhalt = JsonSerializer.Deserialize<Inhalt>(File.ReadAllText(datei));
            _stand = stand;
            return _liste = inhalt?.Kameras ?? [];
        }
    }

    public void Aendern(Func<IReadOnlyList<Kamera>, IEnumerable<Kamera>> wie)
    {
        lock (_schloss)
        {
            List<Kamera> neu = [.. wie(Liste())];
            Directory.CreateDirectory(Ordner);
            var temp = $"{datei}.{Environment.ProcessId}.neu";
            File.WriteAllText(temp, JsonSerializer.Serialize(new Inhalt(neu), Format));
            File.Move(temp, datei, overwrite: true);
            _stand = File.GetLastWriteTimeUtc(datei);
            _liste = neu;
        }
    }

    public void Ersetzen(string id, Func<Kamera, Kamera> wie) => Aendern(l => l.Select(k => k.Id == id ? wie(k) : k));

    private sealed record Inhalt(List<Kamera> Kameras);
}

/// <summary>Fehler, dessen Text so in der Oberfläche stehen darf.</summary>
public class Meldung(string text, Exception? grund = null) : Exception(text, grund);
/// <summary>Die Kamera verlangt eine Anmeldung oder lehnt sie ab.</summary>
public sealed class AnmeldungNoetig(string text) : Meldung(text);
