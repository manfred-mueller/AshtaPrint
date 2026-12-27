namespace AshtaPrint.Kern;

public enum Stufe { Ok, Hinweis, Warnung }

public sealed record Befund(Stufe Stufe, string Titel, string Erklaerung);

/// <summary>Temperaturbereiche eines Filaments. Vorgaben sind Richtwerte, maßgeblich ist das Etikett der Rolle.</summary>
public sealed record Filament(string Name, double DueseVon, double DueseBis, double BettVon, double BettBis, double LuefterMaxProzent)
{
    public static List<Filament> Vorgaben() =>
    [
        new("PETG", 220, 250, 65, 85, 60),
        new("PLA", 190, 230, 45, 65, 100),
    ];
    public override string ToString() => $"{Name} ({DueseVon:0}–{DueseBis:0} °C)";
}

/// <summary>Bauraum und Grenze der Düse. 240 °C ist vorsichtig gewählt, weil beim Ender-3 Pro ab Werk ein PTFE-Schlauch bis an die Düse reicht.</summary>
public sealed record Drucker(string Name, double Breite, double Tiefe, double Hoehe, double DueseGrenze)
{
    public static Drucker Ender3Pro { get; } = new("Ender-3 Pro", 220, 220, 250, 240);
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
            Add(Stufe.Warnung, $"Düse wird bis {g.DueseMaximum:0} °C heiß", $"Als Grenze sind {d.DueseGrenze:0} °C eingetragen. Ein PTFE-Schlauch bis an die Düse kann darüber Schaden nehmen und Dämpfe abgeben.");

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
        if (g.Druckzeit > TimeSpan.FromHours(10) && g.Schichthoehe < 0.28)
            Add(Stufe.Hinweis, $"Langer Druck: {Zeit(g.Druckzeit)}", $"Mit einer größeren Schichthöhe als {g.Schichthoehe:0.##} mm geht es schneller, dafür werden die Schichten sichtbarer.");

        return [.. liste.OrderByDescending(b => b.Stufe)];
    }

    public static string Zeit(TimeSpan? t) => t is { } v ? $"{(int)v.TotalHours} h {v.Minutes:00} min" : "unbekannt";
}
