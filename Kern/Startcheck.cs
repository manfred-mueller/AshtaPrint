using System.Globalization;

namespace AshtaPrint.Kern;

/// <summary>Ein Punkt zum Abhaken vor dem Druck.</summary>
public sealed record Checkpunkt(string Text, string Hilfe);

/// <summary>Rechnet und fragt vor langen Drucken ab, was sonst leicht untergeht. Ganz ohne KI.</summary>
public static class Startcheck
{
    /// <summary>Reserve für Reinigungslinie, Rest im Schlauch und Ungenauigkeit der Waage.</summary>
    private const double Reserve = 1.1, ReserveGramm = 5;

    public static IReadOnlyList<Checkpunkt> Punkte { get; } =
    [
        new("Das Bett ist leer, sauber und fettfrei.", "Liegt noch ein Teil oder ein Rest vom letzten Druck darauf, fährt die Düse dagegen."),
        new("Riemen sind straff, Halterungen und Umlenkrollen sitzen fest.", "Prüfe es, wenn die Motoren aus sind: Druckkopf und Bett lassen sich leicht schieben, und nichts wackelt. Lose Teile verschieben die Schichten."),
        new("Das richtige Filament ist eingelegt und läuft frei ab.", "Die Rolle dreht sich leicht, und auf ihr ist nichts verknotet oder verklemmt."),
        new("Kabel, Kamera und Schlauch haben über den ganzen Weg Platz.", "Auch dann, wenn Bett und Druckkopf ganz außen stehen und der Kopf oben ist."),
        new("Die Düse ist sauber.", "Alte Reste an der Düse landen sonst im Druck oder reißen die erste Schicht ab."),
        new("Ich kann die erste Schicht ansehen und später immer wieder nachsehen.", "Die meisten Fehldrucke zeigen sich schon in der ersten Schicht. Lass den Drucker nicht unbeaufsichtigt laufen."),
    ];

    /// <summary>Übliche Dichte in g/cm³. Null bei unbekanntem Material, dann wird kein Gewicht geraten.</summary>
    public static double? Dichte(string filament)
    {
        // PETG vor PET und PLA, sonst träfe der kürzere Name zuerst.
        foreach (var (name, dichte) in new[] { ("PETG", 1.27), ("PLA", 1.24), ("TPU", 1.21), ("ABS", 1.04) })
            if (filament.Contains(name, StringComparison.OrdinalIgnoreCase)) return dichte;
        return null;
    }

    /// <summary>Gewicht von Filament mit 1,75 mm Durchmesser.</summary>
    public static double? Gramm(double? meter, string filament) =>
        meter is { } m && Dichte(filament) is { } d ? m * Math.PI * 0.875 * 0.875 * d : null;

    /// <summary>Vergleicht den Bedarf mit der gewogenen Rolle. Ohne Gewicht der Rolle nennt der Befund nur den Bedarf.</summary>
    public static Befund Rolle(double? meter, string filament, double? rolleMitSpule, double leereSpule)
    {
        if (meter is not { } m) return new(Stufe.Hinweis, "Filamentbedarf unbekannt", "Die Datei nennt keinen Bedarf. Sieh im Slicer nach, wie viel der Druck braucht.");
        if (Gramm(m, filament) is not { } g)
            return new(Stufe.Hinweis, $"Der Druck braucht {Meter(m)}", $"Für „{filament}“ ist keine Dichte hinterlegt, deshalb fehlt das Gewicht. Der Slicer zeigt es an.");
        var bedarf = $"Der Druck braucht etwa {g:0} g ({Meter(m)}).";
        if (rolleMitSpule is not { } r) return new(Stufe.Hinweis, bedarf, "Wiege die Rolle mit einer Küchenwaage und trage das Gewicht ein.");
        double rest = r - leereSpule;
        if (rest <= 0) return new(Stufe.Warnung, "Das Gewicht passt nicht", "Die ganze Rolle muss mehr wiegen als die leere Spule.");
        if (rest < g) return new(Stufe.Warnung, $"Das reicht nicht: Es fehlen etwa {Math.Max(1, g - rest):0} g", $"{bedarf} Auf der Rolle sind etwa {rest:0} g.");
        if (rest < g * Reserve + ReserveGramm) return new(Stufe.Warnung, $"Das wird sehr knapp: nur etwa {rest - g:0} g übrig", $"{bedarf} Auf der Rolle sind etwa {rest:0} g. Waage und Rechnung sind nicht so genau, nimm lieber eine vollere Rolle.");
        return new(Stufe.Ok, $"Das reicht: danach sind etwa {rest - g:0} g übrig", $"{bedarf} Auf der Rolle sind etwa {rest:0} g.");
    }

    /// <summary>Voraussichtliches Ende in Worten, wenn der Druck jetzt beginnt.</summary>
    public static string Fertig(DateTime jetzt, TimeSpan? druckzeit)
    {
        if (druckzeit is not { } d) return "Die Datei nennt keine Druckzeit.";
        var ende = jetzt + d;
        var tag = (ende.Date - jetzt.Date).Days switch
        {
            0 => "heute",
            1 => "morgen",
            _ => ende.ToString("'am' dddd, dd.MM.", De),
        };
        return $"Startest du jetzt, ist der Druck etwa {tag} um {ende.ToString("HH:mm", De)} Uhr fertig ({Regeln.Zeit(d)}). Aufheizen und Bettmessung kommen dazu.";
    }

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string Meter(double m) => m.ToString("0.0", De) + " m";
}
