namespace AshtaPrint.Kern;

public enum Stufe { Ok, Hinweis, Warnung }

public sealed record Befund(Stufe Stufe, string Titel, string Erklaerung);

/// <summary>Temperaturbereiche eines Filaments. Vorgaben sind Richtwerte, maßgeblich ist das Etikett der Rolle.</summary>
public sealed record Filament(string Name, double DueseVon, double DueseBis, double BettVon, double BettBis, double LuefterMaxProzent, string? Hinweis = null)
{
    public static List<Filament> Vorgaben() =>
    [
        new("PETG", 220, 250, 65, 85, 60),
        new("PLA", 190, 230, 45, 65, 100),
        new("TPU", 220, 245, 40, 75, 50, "Drucke langsam, etwa 20 bis 40 mm/s, und mit wenig Rückzug. Das Filament muss trocken sein. Auf glattem PEI schützt Klebestift das Bett, weil TPU sehr fest haftet."),
        new("ABS", 230, 260, 80, 110, 30, "Beim Drucken entstehen Dämpfe wie Styrol. Lüfte gut, ohne dass Zugluft den Druck trifft. Ohne geschlossenes Gehäuse verziehen sich vor allem größere Teile."),
    ];

    /// <summary>Ergänzt in einer gespeicherten Liste neue Vorgaben. Eigene Werte bleiben, wie sie sind.</summary>
    public static List<Filament> Ergaenzt(List<Filament> gespeichert) =>
        [.. gespeichert, .. Vorgaben().Where(v => !gespeichert.Any(f => string.Equals(f.Name, v.Name, StringComparison.OrdinalIgnoreCase)))];

    public override string ToString() => $"{Name} ({DueseVon:0}–{DueseBis:0} °C)";
}

/// <summary>
/// Bauraum und Höchsttemperaturen im Auslieferungszustand, nach Angaben der Hersteller (Stand Dezember 2026).
/// Bei Ender-3, Pro und V2 gelten vorsichtige 240 °C, weil ab Werk ein PTFE-Schlauch bis an die Düse reicht.
/// </summary>
public sealed record Drucker(string Name, double Breite, double Tiefe, double Hoehe, double DueseGrenze, double? BettGrenze = null)
{
    public static Drucker Ender3Pro { get; } = new("Ender-3 Pro", 220, 220, 250, 240, 100);

    public static IReadOnlyList<Drucker> Vorgaben { get; } =
    [
        new("Ender-3", 220, 220, 250, 240, 100),
        Ender3Pro,
        new("Ender-3 V2", 220, 220, 250, 240, 100),
        new("Ender-3 S1", 220, 220, 270, 260, 100),
        new("Ender-3 S1 Pro", 220, 220, 270, 300, 110),
        new("Ender-3 V3 SE", 220, 220, 250, 260, 100),
        new("Prusa MINI+", 180, 180, 180, 280, 100),
        new("Prusa i3 MK3S+", 250, 210, 210, 290, 120),
        new("Prusa MK4S", 250, 210, 220, 290, 120),
        new("Anycubic Kobra 2", 220, 220, 250, 260, 110),
        new("Elegoo Neptune 3 Pro", 225, 225, 280, 260, 100),
        new("Sovol SV06", 220, 220, 250, 300, 100),
    ];

    /// <summary>
    /// Ordnet einen gespeicherten Drucker einer Vorgabe zu. Bis 0.5 gab es nur den Ender-3 Pro ohne Bettgrenze,
    /// und wer dessen Werte von Hand geändert hat, behält sie als eigenen Drucker.
    /// </summary>
    public static Drucker Zugeordnet(Drucker d)
    {
        if (Vorgaben.FirstOrDefault(v => v.Name == d.Name) is not { } v) return d;
        return d == v || d == v with { BettGrenze = null } ? v : d with { Name = d.Name + " (angepasst)" };
    }

    public override string ToString() => Name;
}

/// <summary>Feste Prüfungen vor dem Druck, ganz ohne KI.</summary>
public static class Regeln
{
    public static List<Befund> Pruefen(GcodeInfo g, Filament f, Drucker d)
    {
        var liste = new List<Befund>();
        void Add(Stufe s, string t, string e) => liste.Add(new(s, t, e));

        void Bereich(string was, double? ist, double von, double bis)
        {
            if (ist is null) Add(Stufe.Hinweis, $"{was}: nicht gefunden", "Die Datei setzt keine Temperatur. Bitte im Slicer nachsehen.");
            else if (ist < von) Add(Stufe.Warnung, $"{was}: {ist:0} °C ist zu niedrig", $"Für {f.Name} sind {von:0} bis {bis:0} °C eingetragen. Ist das richtige Filament ausgewählt?");
            else if (ist > bis) Add(Stufe.Warnung, $"{was}: {ist:0} °C ist zu hoch", $"Für {f.Name} sind {von:0} bis {bis:0} °C eingetragen. Ist das richtige Filament ausgewählt?");
            else Add(Stufe.Ok, $"{was}: {ist:0} °C passt", $"Der Bereich für {f.Name} ist {von:0} bis {bis:0} °C.");
        }

        Bereich("Düse", g.DueseDruck, f.DueseVon, f.DueseBis);
        if (g.DueseErsteSchicht is { } erste && erste != g.DueseDruck)
            Bereich("Düse, erste Schicht", erste, f.DueseVon, f.DueseBis);
        Bereich("Bett", g.Bett, f.BettVon, f.BettBis);

        if (g.DueseMaximum > d.DueseGrenze)
            Add(Stufe.Warnung, $"Düse wird bis {g.DueseMaximum:0} °C heiß", $"Für {d.Name} sind höchstens {d.DueseGrenze:0} °C eingetragen. Reicht ein PTFE-Schlauch bis an die Düse, kann er bei zu viel Hitze Schaden nehmen und Dämpfe abgeben.");
        if (g.Bett > d.BettGrenze)
            Add(Stufe.Warnung, $"Bett soll {g.Bett:0} °C heiß werden", $"Für {d.Name} sind höchstens {d.BettGrenze:0} °C eingetragen. Der Drucker erreicht das womöglich nicht und bricht ab.");

        if (g.MaxX is { } x && g.MaxY is { } y && g.MaxZ is { } z)
        {
            bool passt = x <= d.Breite && y <= d.Tiefe && z <= d.Hoehe && (g.MinX ?? 0) >= 0 && (g.MinY ?? 0) >= 0;
            Add(passt ? Stufe.Ok : Stufe.Warnung,
                passt ? "Modell passt auf den Drucker" : "Modell ragt über den Bauraum hinaus",
                $"Belegt bis X {x:0}, Y {y:0}, Z {z:0} mm. Verfügbar: {d.Breite:0} × {d.Tiefe:0} × {d.Hoehe:0} mm.");
        }
        else Add(Stufe.Hinweis, "Modellgröße nicht gefunden", "Die Angaben MAXX, MAXY und MAXZ fehlen in der Datei.");

        if (!g.HatHoming)
            Add(Stufe.Warnung, "Kein Homing (G28) im Startcode", "Ohne G28 kennt der Drucker seine Position nicht.");
        if (g.MisstKaltesBett)
            Add(Stufe.Hinweis, "Bett wird kalt vermessen", "G29 läuft, bevor das Bett warm ist. Warm gemessen passt die erste Schicht besser.");
        if (g.LuefterProzent > f.LuefterMaxProzent)
            Add(Stufe.Hinweis, $"Lüfter läuft meist mit {g.LuefterProzent:0} %", $"Für {f.Name} sind höchstens {f.LuefterMaxProzent:0} % eingetragen. Zu viel Luft kann die Schichten schlechter verbinden.");
        if (f.Hinweis is { } hinweis)
            Add(Stufe.Hinweis, $"Tipps für {f.Name}", hinweis);
        if (g.Druckzeit > TimeSpan.FromHours(10) && g.Schichthoehe < 0.28)
            Add(Stufe.Hinweis, $"Langer Druck: {Zeit(g.Druckzeit)}", $"Mit einer größeren Schichthöhe als {g.Schichthoehe:0.##} mm geht es schneller, dafür werden die Schichten sichtbarer.");

        return [.. liste.OrderByDescending(b => b.Stufe)];
    }

    public static string Zeit(TimeSpan? t) => t is { } v ? $"{(int)v.TotalHours} h {v.Minutes:00} min" : "unbekannt";
}
