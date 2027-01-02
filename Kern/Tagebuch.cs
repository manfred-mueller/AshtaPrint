using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AshtaPrint.Kern;

public enum Ergebnis { Offen, Gut, Brauchbar, Misslungen }

/// <summary>Ein Druck im Tagebuch. Das Foto liegt als eigene Datei daneben.</summary>
public sealed record Eintrag
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public DateTime Zeit { get; init; }
    public string Datei { get; init; } = "";
    public string Drucker { get; init; } = "";
    public string Filament { get; init; } = "";
    /// <summary>Lesbare Zeilen wie „Düse: 225 °C“, damit alte Einträge auch nach Änderungen am Programm stimmen.</summary>
    public IReadOnlyList<string> Einstellungen { get; init; } = [];
    public Ergebnis Ergebnis { get; init; }
    public string Notiz { get; init; } = "";
    public bool HatFoto { get; init; }

    public static Eintrag Neu(DateTime zeit, string datei, string drucker, string filament, GcodeInfo? g) =>
        new() { Zeit = zeit, Datei = datei, Drucker = drucker, Filament = filament, Einstellungen = g is null ? [] : KiTexte.EinstellungsZeilen(g) };
}

/// <summary>Drucktagebuch in einem Ordner auf dem PC. Jede Änderung wird sofort gespeichert.</summary>
public sealed class Tagebuch(string ordner)
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly List<Eintrag> _eintraege = [];
    private string Datei => Path.Combine(ordner, "tagebuch.json");
    private bool _gelesen;

    public string Ordner => ordner;
    public event Action? Geaendert;

    /// <summary>Neueste zuerst.</summary>
    public IReadOnlyList<Eintrag> Eintraege => [.. _eintraege.OrderByDescending(e => e.Zeit)];

    /// <summary>Wirft bei einer beschädigten Datei. Danach ist das Schreiben gesperrt, damit nichts verloren geht.</summary>
    public void Laden()
    {
        _gelesen = false;
        _eintraege.Clear();
        if (File.Exists(Datei))
            _eintraege.AddRange((JsonSerializer.Deserialize<List<Eintrag>>(File.ReadAllText(Datei), Format) ?? []).Where(e => Guid.TryParseExact(e.Id, "N", out _)));
        _gelesen = true;
    }

    /// <summary>Legt den Eintrag an oder ersetzt den mit derselben Kennung.</summary>
    /// <param name="foto">Neues Foto als JPEG. Null lässt ein vorhandenes unverändert.</param>
    public void Speichern(Eintrag e, byte[]? foto = null)
    {
        Pruefen();
        if (foto is not null)
        {
            Directory.CreateDirectory(ordner);
            Schreiben(FotoPfad(e), foto);
            e = e with { HatFoto = true };
        }
        var neu = _eintraege.Where(x => x.Id != e.Id).Append(e).ToList();
        ListeSchreiben(neu);
        Geaendert?.Invoke();
    }

    public void Loeschen(Eintrag e)
    {
        Pruefen();
        ListeSchreiben([.. _eintraege.Where(x => x.Id != e.Id)]);
        File.Delete(FotoPfad(e));
        Geaendert?.Invoke();
    }

    /// <summary>Noch offener Eintrag zu dieser Datei ohne Foto, etwa aus dem Startcheck. Er wird ergänzt statt verdoppelt.</summary>
    public Eintrag? OffenerZu(string datei) =>
        datei.Length == 0 ? null : Eintraege.FirstOrDefault(e => e.Datei == datei && e.Ergebnis == Ergebnis.Offen && !e.HatFoto);

    /// <summary>Jüngster offener Eintrag zu dieser Datei aus den letzten drei Tagen. Länger dauert kaum ein Druck samt Startcheck davor.</summary>
    public Eintrag? JuengsterOffener(string datei, DateTime jetzt) =>
        datei.Length == 0 ? null : Eintraege.FirstOrDefault(e => e.Datei == datei && e.Ergebnis == Ergebnis.Offen && e.Zeit > jetzt.AddDays(-3));

    public byte[]? Foto(Eintrag e) => e.HatFoto && File.Exists(FotoPfad(e)) ? File.ReadAllBytes(FotoPfad(e)) : null;

    /// <summary>
    /// Bewertete Drucke mit gleichem Material und Drucker als Text für die KI. Leer, wenn es keine gibt.
    /// Dateinamen bleiben wie bei der übrigen Anfrage draußen.
    /// </summary>
    public string Erfahrungen(string filament, string drucker, int hoechstens = 5)
    {
        var passend = Eintraege.Where(e => e.Ergebnis != Ergebnis.Offen && e.Filament == filament && e.Drucker == drucker
            && (e.Einstellungen.Count > 0 || e.Notiz.Trim().Length > 0)).Take(hoechstens).ToList();
        if (passend.Count == 0) return "";
        var t = new StringBuilder("Frühere Drucke mit diesem Drucker und Material, neueste zuerst:");
        foreach (var e in passend)
        {
            t.Append($"\n- Ergebnis {e.Ergebnis.ToString().ToLowerInvariant()}");
            if (e.Einstellungen.Count > 0) t.Append(": " + string.Join(", ", e.Einstellungen.Select(CuraNamen.Lesbar)));
            var notiz = string.Join(' ', e.Notiz.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (notiz.Length > 0) t.Append(". Notiz: " + (notiz.Length > 200 ? notiz[..200] + "…" : notiz));
        }
        return t.ToString();
    }

    private void Pruefen()
    {
        if (!_gelesen) throw new IOException("Das Tagebuch ließ sich nicht lesen und bleibt deshalb unverändert.");
    }

    private void ListeSchreiben(List<Eintrag> neu)
    {
        Directory.CreateDirectory(ordner);
        Schreiben(Datei, JsonSerializer.SerializeToUtf8Bytes(neu, Format));
        _eintraege.Clear();
        _eintraege.AddRange(neu);
    }

    private static void Schreiben(string pfad, byte[] inhalt)
    {
        File.WriteAllBytes(pfad + ".neu", inhalt);
        File.Move(pfad + ".neu", pfad, overwrite: true);
    }

    private string FotoPfad(Eintrag e) => Path.Combine(ordner, e.Id + ".jpg");
}
