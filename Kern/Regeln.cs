namespace AshtaPrint.Kern;

/// <summary>Ein Tipp verbessert etwas, das auch so klappt. Hinweis und Warnung nennen etwas, das den Druck stören kann.</summary>
public enum Stufe { Ok, Tipp, Hinweis, Warnung }

public sealed record Befund(Stufe Stufe, string Titel, string Erklaerung, Vorschlag? Vorschlag = null);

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
    public static IReadOnlyList<Drucker> Vorgaben { get; } = [.. DruckerListe.Gruppen.SelectMany(g => g.Modelle)];
    public static Drucker Ender3Pro { get; } = Vorgaben.Single(d => d.Name == "Ender-3 Pro");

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
        void Add(Stufe s, string t, string e, Vorschlag? v = null) => liste.Add(new(s, t, e, v));
        var gut = Richtwert.Fuer(f.Name);

        // Nie einen Wert vorschlagen, den Filament oder Drucker nicht vertragen. Zwei Warnungen zum selben Feld nennen so auch dieselbe Zahl.
        static double? Ziel(double? gut, double von, double bis, double? grenze)
        {
            bis = Math.Min(bis, grenze ?? bis);
            return von > bis ? null : Math.Clamp(gut ?? Math.Round((von + bis) / 10) * 5, von, bis);
        }
        double? duese = Ziel(gut?.Duese, f.DueseVon, f.DueseBis, d.DueseGrenze), bett = Ziel(gut?.Bett, f.BettVon, f.BettBis, d.BettGrenze);

        void Bereich(string was, double? ist, double von, double bis, CuraFeld feld, double? ziel)
        {
            if (ist is null) Add(Stufe.Hinweis, $"{was}: nicht gefunden", "Die Datei setzt keine Temperatur. Bitte im Slicer nachsehen.");
            else if (ist < von || ist > bis)
                Add(Stufe.Warnung, $"{was}: {ist:0} °C ist zu {(ist < von ? "niedrig" : "hoch")}",
                    $"{f.Name} braucht {von:0} bis {bis:0} °C. Ist ein anderes Filament eingelegt, wähle es oben aus, statt die Temperatur zu ändern." +
                    (ziel is null ? $" Für {d.Name} ist {f.Name} zu heiß." : ""),
                    ziel is { } z ? new(feld, z, "°C") : null);
            else Add(Stufe.Ok, $"{was}: {ist:0} °C passt", $"Der Bereich für {f.Name} ist {von:0} bis {bis:0} °C.");
        }

        Bereich("Düse", g.DueseDruck, f.DueseVon, f.DueseBis, CuraFeld.Duese, duese);
        if (g.DueseErsteSchicht is { } erste && erste != g.DueseDruck)
            // Passt die Düse sonst, soll die erste Schicht genauso heiß sein.
            Bereich("Düse, erste Schicht", erste, f.DueseVon, f.DueseBis, CuraFeld.DueseErste,
                g.DueseDruck is { } haupt && haupt >= f.DueseVon && haupt <= Math.Min(f.DueseBis, d.DueseGrenze) ? haupt : duese);
        Bereich("Bett", g.Bett, f.BettVon, f.BettBis, CuraFeld.Bett, bett);

        if (g.DueseMaximum > d.DueseGrenze)
            Add(Stufe.Warnung, $"Düse wird bis {g.DueseMaximum:0} °C heiß", $"Für {d.Name} sind höchstens {d.DueseGrenze:0} °C eingetragen. Reicht ein PTFE-Schlauch bis an die Düse, kann er bei zu viel Hitze Schaden nehmen und Dämpfe abgeben.",
                duese is { } zd ? new(g.DueseDruck > d.DueseGrenze ? CuraFeld.Duese : CuraFeld.DueseErste, zd, "°C") : null);
        if (g.Bett > d.BettGrenze)
            Add(Stufe.Warnung, $"Bett soll {g.Bett:0} °C heiß werden", $"Für {d.Name} sind höchstens {d.BettGrenze:0} °C eingetragen. Der Drucker erreicht das womöglich nicht und bricht ab.",
                bett is { } zb ? new(CuraFeld.Bett, zb, "°C") : null);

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
            Add(Stufe.Hinweis, $"Lüfter läuft meist mit {g.LuefterProzent:0} %", $"Für {f.Name} sind höchstens {f.LuefterMaxProzent:0} % eingetragen. Zu viel Luft kann die Schichten schlechter verbinden.",
                new(CuraFeld.Luefter, Math.Min(gut?.Luefter ?? f.LuefterMaxProzent, f.LuefterMaxProzent), "%"));
        else if (g.LuefterProzent < gut?.LuefterMin)
            Add(Stufe.Hinweis, $"Lüfter läuft meist nur mit {g.LuefterProzent:0} %", $"{f.Name} braucht viel Luft. Sonst hängen Überhänge durch und Kanten werden unsauber.",
                new(CuraFeld.Luefter, Math.Min(gut.Luefter, f.LuefterMaxProzent), "%"));
        if (gut is not null && g.LuefterErsteSchicht > 0)
            Add(Stufe.Hinweis, $"Erste Schicht: Lüfter läuft mit {g.LuefterErsteSchicht:0} %", "Ohne Lüfter haftet die erste Schicht besser auf dem Bett.", new(CuraFeld.LuefterErste, 0, "%"));

        bool spartipp = false;
        if (gut is not null && IstEinfach(d)) Tempo(g, f, d, gut, Add, out spartipp);

        if (f.Hinweis is { } hinweis)
            Add(Stufe.Tipp, $"Tipps für {f.Name}", hinweis);
        // Nur ein Spartipp auf einmal.
        if (!spartipp && g.Druckzeit > TimeSpan.FromHours(10) && g.Schichthoehe < 0.28)
            Add(Stufe.Tipp, $"Langer Druck: {Zeit(g.Druckzeit)}", $"Mit einer größeren Schichthöhe als {g.Schichthoehe:0.##} mm geht es schneller, dafür werden die Schichten sichtbarer.");

        return [.. liste.OrderByDescending(b => b.Stufe)];
    }

    /// <summary>
    /// Ältere und einfache Modelle, erkennbar an der vorsichtigen Grenze von 240 °C (siehe <see cref="DruckerListe"/>). Nur für sie gelten
    /// die Tempo-Richtwerte. Neuere Drucker schaffen je nach Modell ein Vielfaches davon, da wäre eine feste Grenze falsch.
    /// </summary>
    public static bool IstEinfach(Drucker d) => d.DueseGrenze <= 240;

    private static void Tempo(GcodeInfo g, Filament f, Drucker d, Richtwert gut, Action<Stufe, string, string, Vorschlag?> add, out bool spartipp)
    {
        spartipp = false;
        // Curas Vorgabe ist 30 mm/s, bei Creality-Druckern 20.
        if (g.TempoErsteSchicht > 30)
            add(Stufe.Hinweis, $"Erste Schicht: {g.TempoErsteSchicht:0} mm/s ist schnell", "Langsam gedruckt haftet die erste Schicht besser.", new(CuraFeld.TempoErste, 20, "mm/s"));

        (string Was, double? Ist, CuraFeld Feld, string[] Schluessel)[] teile =
        [
            ("Außenwand", g.TempoAussenwand, CuraFeld.TempoAussen, ["speed_wall_0", "speed_wall"]),
            ("Innenwand", g.TempoInnenwand, CuraFeld.TempoInnen, ["speed_wall_x", "speed_wall"]),
            ("Oben und unten", g.TempoFlaeche, CuraFeld.TempoFlaeche, ["speed_topbottom"]),
            ("Füllung", g.TempoFuellung, CuraFeld.TempoFuellung, ["speed_infill"]),
        ];
        var schnell = teile.Where(t => t.Ist > gut.TempoMax).OrderByDescending(t => t.Ist).ToList();
        if (schnell.Count > 0)
        {
            // Die anderen Tempi folgen in Cura der Druckgeschwindigkeit, außer sie sind einzeln geändert.
            var einzeln = schnell.FirstOrDefault(t => t.Schluessel.Any(g.ProfilAenderungen.ContainsKey));
            var (was, ist, feld, _) = einzeln.Feld is null ? schnell[0] : einzeln;
            add(Stufe.Hinweis, $"{was}: {ist:0} mm/s ist schnell für {f.Name}", $"Auf Druckern wie {d.Name} klappt {f.Name} meist bis {gut.TempoMax:0} mm/s. Schneller haften die Schichten schlechter, oder es kommt zu wenig Filament.",
                new(einzeln.Feld is null ? CuraFeld.Tempo : feld, gut.TempoMax, "mm/s"));
            return;
        }

        // Cura druckt die Innenwand ab Werk doppelt so schnell wie die Außenwand, im Profil für Creality aber gleich langsam.
        if (g.TempoInnenwand is not (> 0 and < 40) || g.TempoInnenwand > g.TempoAussenwand || g.Druckzeit is not { } zeit) return;
        double alt = g.TempoInnenwand.Value, neu = Math.Min(Math.Floor(alt * 1.5 / 5) * 5, gut.TempoMax);
        if (neu <= alt) return;
        double minuten = g.WegInnenwand * (1 / alt - 1 / neu) / 60;
        if (minuten < 10 || minuten < zeit.TotalMinutes * 0.05) return;
        add(Stufe.Tipp, $"Zeit sparen: Innenwand mit {neu:0} statt {alt:0} mm/s",
            $"Das spart bis zu {(minuten < 60 ? $"{Math.Floor(minuten / 5) * 5:0} Minuten" : Zeit(TimeSpan.FromMinutes(Math.Floor(minuten / 5) * 5)))}. Die Außenwand bleibt langsam, deshalb sieht der Druck von außen gleich aus.", new(CuraFeld.TempoInnen, neu, "mm/s"));
        spartipp = true;
    }

    public static string Zeit(TimeSpan? t) => t is { } v ? $"{(int)v.TotalHours} h {v.Minutes:00} min" : "unbekannt";
}
