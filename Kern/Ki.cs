using System.Globalization;
using System.Text;

namespace AshtaPrint.Kern;

/// <summary>Eine Frage an die KI. Text und Bild sind genau das, was die Oberfläche vorher anzeigt.</summary>
public sealed record KiFrage(string Text, byte[]? BildJpeg);

/// <summary>Antwort in fester Form: ein Vorschlag, dazu getrennt nach Sicherheit, was zu sehen ist.</summary>
public sealed record KiAntwort(
    string Vorschlag, string Begruendung, string Einstellung, double? NeuerWert,
    IReadOnlyList<string> Sicher, IReadOnlyList<string> Vielleicht, IReadOnlyList<string> NichtErkennbar,
    string Nachteil = "", bool Bruch = false);

/// <summary>Alle KI-Zugriffe laufen hierüber. Ein anderer Anbieter ist eine weitere Klasse.</summary>
public interface IKiAnbieter
{
    string Name { get; }
    Task<KiAntwort> FragenAsync(KiFrage frage, CancellationToken ct = default);
}

/// <summary>Fehler, dessen Text sich direkt anzeigen lässt.</summary>
public sealed class KiFehler(string text, Exception? innen = null) : Exception(text, innen);

public static class KiTexte
{
    public const string Duese = "Düsentemperatur", Bett = "Betttemperatur", Luefter = "Lüfter", Keine = "Keine";

    public static readonly string[] Einstellungen =
        [Duese, Bett, Luefter, "Druckgeschwindigkeit", "Rückzug", "Materialfluss", "Schichthöhe", "Erste Schicht", "Wandzahl", "Füllung", "Druckrichtung", "Bauteilform", "Anderes", Keine];

    public const string Rolle =
        "Du berätst einen Einsteiger beim 3D-Druck. Antworte auf Deutsch, kurz und in einfachen Worten. " +
        "Beschreibt die Frage ein Problem, ist das die Hauptsache und wichtiger als Schönheitsfehler auf dem Foto. " +
        "Ist etwas gebrochen oder haften Schichten schlecht, geht es um Festigkeit: Denke an Form und Dicke des Bauteils, Druckrichtung, Wandzahl, Füllung und Schichthaftung, " +
        "und schlage dann keine kühlere Düse und keinen stärkeren Lüfter vor. " +
        "Sieht ein Teil beschädigt oder unvollständig aus, sag das, auch wenn du nicht sicher bist. " +
        "Sind Einstellungen angegeben, gehe von diesen Werten aus und schlage nichts vor, was schon so eingestellt ist. " +
        "Sind frühere Drucke angegeben, berücksichtige, was dort gut lief und was misslang. " +
        "Schlage genau eine Änderung vor, die als Erstes sinnvoll ist, mit konkretem Wert, wenn es einen gibt. " +
        "Ist nichts zu verbessern, sag das und wähle als Einstellung \"Keine\". " +
        "Nenne ehrlich den wichtigsten Nachteil oder Aufwand dieser Änderung, zum Beispiel Stützen, längere Druckzeit oder schwächere Schichthaftung. " +
        "Trenne streng zwischen sicher Erkennbarem und Vermutungen. Rate nicht. " +
        "Als sicher erkennbar zählt nur, was du selbst auf dem Foto siehst, nicht was nur in der Frage steht. " +
        "Nenne je Liste höchstens drei Punkte mit je höchstens 20 Wörtern, die Begründung in höchstens zwei Sätzen.";

    public const string FrageStandard = "Welche Druckfehler siehst du, und was sollte ich als Erstes ändern?";

    /// <summary>Baut den Text der Anfrage. Dateinamen bleiben bewusst draußen.</summary>
    public static string Baue(string frage, Filament f, Drucker d, GcodeInfo? g, string erfahrungen = "")
    {
        var t = new StringBuilder();
        t.AppendLine(frage.Trim().Length > 0 ? frage.Trim() : FrageStandard);
        t.AppendLine();
        t.AppendLine($"Drucker: {d.Name}. Material: {f.Name}, vorgesehen {f.DueseVon:0} bis {f.DueseBis:0} °C Düse und {f.BettVon:0} bis {f.BettBis:0} °C Bett.");
        if (erfahrungen.Length > 0) t.AppendLine().AppendLine(erfahrungen).AppendLine();
        if (g is null) { t.Append("Die Einstellungen dieses Drucks sind nicht bekannt."); return t.ToString(); }

        t.AppendLine("Einstellungen dieses Drucks:");
        foreach (var z in EinstellungsZeilen(g)) t.AppendLine("- " + z);
        return t.ToString().TrimEnd();
    }

    /// <summary>Bekannte Einstellungen des Drucks, je Zeile eine, ohne Dateinamen.</summary>
    public static IReadOnlyList<string> EinstellungsZeilen(GcodeInfo g)
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        var t = new List<string>();
        void Zeile(string name, double? wert, string einheit)
        { if (wert is { } w) t.Add($"{name}: {w.ToString("0.##", de)} {einheit}"); }
        Zeile("Düse", g.DueseDruck, "°C");
        Zeile("Düse, erste Schicht", g.DueseErsteSchicht, "°C");
        Zeile("Bett", g.Bett, "°C");
        Zeile("Schichthöhe", g.Schichthoehe, "mm");
        Zeile("Lüfter meist", g.LuefterProzent, "%");
        if (g.Wandzahl is { } n) t.Add(g.WandzahlGeschaetzt ? $"Wände: etwa {n} (aus den Bahnen geschätzt)" : $"Wände: {n}");
        foreach (var (name, wert) in g.ProfilAenderungen.Where(p => p.Key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && p.Value.Length <= 30).Take(20))
            // Steht oben schon als gemessener Wert.
            if (!(name == "wall_line_count" && g.Wandzahl is not null) && !(name == "layer_height" && g.Schichthoehe is not null)) t.Add(CuraNamen.Zeile(name, wert));
        return t;
    }

    /// <summary>Beschreibt der Benutzer einen Bruch oder schlechte Schichthaftung?</summary>
    public static bool GehtUmFestigkeit(string frage) =>
        new[] { "gebrochen", "bricht", "bruch", "brüchig", "brach", "abgebrochen", "gerissen", "reißt", "löst sich in schichten", "schichthaftung" }
            .Any(w => frage.Contains(w, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Prüft den Vorschlag mit festen Regeln. Null heißt: nichts zu beanstanden.</summary>
    /// <param name="frage">Nur der vom Benutzer geschriebene Teil.</param>
    /// <param name="g">Einstellungen des Drucks, falls bekannt und mitgeschickt.</param>
    public static string? Warnung(KiAntwort a, Filament f, Drucker d, string frage = "", GcodeInfo? g = null)
    {
        if ((a.Bruch || GehtUmFestigkeit(frage)) && a.Einstellung == Duese && (g?.DueseDruck is null || a.NeuerWert is null || a.NeuerWert < g.DueseDruck))
            return "Vorsicht: Hier geht es um einen Bruch oder schlechte Schichthaftung. Eine kühlere Düse lässt die Schichten meist schlechter haften und kann das Teil schwächer machen.";
        if (a.NeuerWert is not { } w) return null;
        if (a.Einstellung == Duese && w > d.DueseGrenze)
            return $"Vorsicht: {w:0} °C liegt über der eingetragenen Grenze von {d.DueseGrenze:0} °C für deinen Drucker.";
        if (a.Einstellung == Bett && w > d.BettGrenze)
            return $"Vorsicht: {w:0} °C liegt über der eingetragenen Grenze von {d.BettGrenze:0} °C für das Bett deines Druckers.";
        if (a.Einstellung == Duese && (w < f.DueseVon || w > f.DueseBis))
            return $"Vorsicht: {w:0} °C liegt außerhalb des Bereichs für {f.Name} ({f.DueseVon:0} bis {f.DueseBis:0} °C).";
        if (a.Einstellung == Bett && (w < f.BettVon || w > f.BettBis))
            return $"Vorsicht: {w:0} °C liegt außerhalb des Bettbereichs für {f.Name} ({f.BettVon:0} bis {f.BettBis:0} °C).";
        if (a.Einstellung == Luefter && (w < 0 || w > f.LuefterMaxProzent))
            return $"Vorsicht: {w:0} % liegt außerhalb des Lüfterbereichs für {f.Name} (höchstens {f.LuefterMaxProzent:0} %).";
        return null;
    }
}
