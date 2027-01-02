namespace AshtaPrint.Kern;

/// <summary>Bereich im Bild als Anteile von 0 bis 1, damit er bei jeder Auflösung passt.</summary>
public sealed record Bereich(double X, double Y, double Breite, double Hoehe)
{
    /// <summary>Aus zwei Ecken, auf das Bild begrenzt. Null, wenn kaum etwas übrig bleibt.</summary>
    public static Bereich? Aus(double x1, double y1, double x2, double y2)
    {
        double l = Math.Clamp(Math.Min(x1, x2), 0, 1), r = Math.Clamp(Math.Max(x1, x2), 0, 1);
        double o = Math.Clamp(Math.Min(y1, y2), 0, 1), u = Math.Clamp(Math.Max(y1, y2), 0, 1);
        return r - l < 0.01 || u - o < 0.01 ? null : new(l, o, r - l, u - o);
    }

    /// <summary>Derselbe Ausschnitt, nachdem das Bild um 90° im Uhrzeigersinn gedreht wurde.</summary>
    public Bereich Gedreht() => new(Math.Clamp(1 - Y - Hoehe, 0, 1), X, Hoehe, Breite);

    /// <summary>In Bildpunkten, nach außen gerundet: Beim Ausblenden bleibt so kein Rand sichtbar.</summary>
    public (int X, int Y, int Breite, int Hoehe) Punkte(int breite, int hoehe)
    {
        // Der kleine Abzug fängt Rechenungenauigkeit wie 0,30000000000000004 auf.
        const double e = 1e-6;
        int l = Math.Clamp((int)Math.Floor(X * breite + e), 0, breite - 1), o = Math.Clamp((int)Math.Floor(Y * hoehe + e), 0, hoehe - 1);
        int r = Math.Clamp((int)Math.Ceiling((X + Breite) * breite - e), l + 1, breite), u = Math.Clamp((int)Math.Ceiling((Y + Hoehe) * hoehe - e), o + 1, hoehe);
        return (l, o, r - l, u - o);
    }
}
