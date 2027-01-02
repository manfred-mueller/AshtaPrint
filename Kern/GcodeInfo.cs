using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AshtaPrint.Kern;

/// <summary>Was sich aus einer G-Code-Datei (vor allem von Cura) ablesen lässt. Fehlt etwas, bleibt es null.</summary>
public sealed class GcodeInfo
{
    public TimeSpan? Druckzeit { get; private set; }
    public double? FilamentMeter { get; private set; }
    public double? Schichthoehe { get; private set; }
    public int? Schichten { get; private set; }
    public string? Zieldrucker { get; private set; }
    public string? Slicer { get; private set; }
    public double? MinX { get; private set; }
    public double? MinY { get; private set; }
    public double? MaxX { get; private set; }
    public double? MaxY { get; private set; }
    public double? MaxZ { get; private set; }

    /// <summary>Düse beim Beginn der ersten Schicht.</summary>
    public double? DueseErsteSchicht { get; private set; }
    /// <summary>Zuletzt gesetzte Düsentemperatur über 0 (gilt für den Hauptteil des Drucks).</summary>
    public double? DueseDruck { get; private set; }
    public double? DueseMaximum { get; private set; }
    public double? Bett { get; private set; }
    /// <summary>
    /// Lüfterstufe in Prozent, die in den meisten Schichten gilt. Nicht das Maximum: Cura dreht
    /// bei Brücken und sehr kleinen Schichten kurz auf 100 %, und das ist so gewollt.
    /// </summary>
    public double? LuefterProzent { get; private set; }

    /// <summary>Höchste Lüfterstufe in der ersten Schicht, in Prozent.</summary>
    public double? LuefterErsteSchicht { get; private set; }

    /// <summary>
    /// Eingestelltes Tempo in mm/s ab der zweiten Schicht. Kleine Schichten bremst Cura, deshalb zählt das höchste Tempo,
    /// mit dem mindestens 3 % des Weges gedruckt werden.
    /// </summary>
    public double? TempoAussenwand { get; private set; }
    public double? TempoInnenwand { get; private set; }
    public double? TempoFlaeche { get; private set; }
    public double? TempoFuellung { get; private set; }
    public double? TempoErsteSchicht { get; private set; }
    /// <summary>Weg der Innenwände in mm, der ungebremst gedruckt wird.</summary>
    public double WegInnenwand { get; private set; }

    /// <summary>
    /// Zahl der Wände. Steht sie nicht als geänderter Wert in der Datei, wird sie aus den Bahnen geschätzt:
    /// innere je äußere Wandbahn, davon der häufigste Wert aller Schichten. Curas Vorgabe hängt vom Material ab und steht nicht in der Datei.
    /// </summary>
    public int? Wandzahl { get; private set; }
    public bool WandzahlGeschaetzt { get; private set; }

    public bool HatHoming { get; private set; }
    public bool HatBettmessung { get; private set; }
    /// <summary>True, wenn G29 läuft, bevor auf das warme Bett gewartet wurde.</summary>
    public bool MisstKaltesBett { get; private set; }

    /// <summary>In Cura geänderte Profilwerte aus dem Block SETTING_3 am Dateiende.</summary>
    public IReadOnlyDictionary<string, string> ProfilAenderungen { get; private set; } = new Dictionary<string, string>();

    public static async Task<GcodeInfo> LesenAsync(Stream stream, CancellationToken ct = default)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        var info = new GcodeInfo();
        var setting3 = new StringBuilder();
        bool inSchicht = false, bettGewartet = false;
        double luefter = 0;
        var luefterJeSchicht = new Dictionary<double, int>();
        int wand = 0, aussen = 0, innen = 0;   // wand: 0 keine, 1 außen, 2 innen
        bool inBahn = false;
        var waendeJeSchicht = new Dictionary<int, int>();
        int schicht = 0;   // 1 ist die erste, bei einem Raft beginnt Cura unter null zu zählen
        var wege = new Dictionary<double, double>[5];   // je Tempo der Weg: 0 außen, 1 innen, 2 oben und unten, 3 Füllung, 4 erste Schicht
        for (int i = 0; i < wege.Length; i++) wege[i] = [];
        int art = -1;
        double x = 0, y = 0, tempo = 0;
        bool relativ = false;
        void Bewegung(string z, bool druckt)
        {
            double nx = relativ ? 0 : x, ny = relativ ? 0 : y;
            bool e = false, xy = false;
            foreach (var teil in z.AsSpan(3).Split(' '))
            {
                var w = z.AsSpan(3)[teil];
                if (w.Length < 2 || !double.TryParse(w[1..], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) continue;
                switch (w[0])
                {
                    case 'X': nx = v; xy = true; break;
                    case 'Y': ny = v; xy = true; break;
                    case 'F': tempo = v / 60; break;
                    case 'E': e = true; break;
                }
            }
            if (relativ) { nx += x; ny += y; }
            double weg = Math.Sqrt((nx - x) * (nx - x) + (ny - y) * (ny - y));
            (x, y) = (nx, ny);
            if (!druckt || !e || !xy || art < 0 || schicht == 0 || tempo <= 0) return;
            var d = wege[schicht == 1 ? 4 : art];
            var t = Math.Round(tempo);
            d[t] = d.GetValueOrDefault(t) + weg;
        }
        void SchichtZaehlen()
        {
            if (aussen > 0) { int w = 1 + (int)Math.Round((double)innen / aussen); waendeJeSchicht[w] = waendeJeSchicht.GetValueOrDefault(w) + 1; }
            aussen = innen = 0;
        }

        while (await reader.ReadLineAsync(ct) is { } roh)
        {
            if (roh.StartsWith(";SETTING_3 ", StringComparison.Ordinal)) { setting3.Append(roh, 11, roh.Length - 11); continue; }
            if (roh.StartsWith(';'))
            {
                if (roh.StartsWith(";LAYER:")) { SchichtZaehlen(); wand = 0; art = -1; schicht++; if (schicht == 1) info.LuefterErsteSchicht = Math.Round(luefter / 255 * 100); }
                else if (roh.StartsWith(";TYPE:")) { wand = roh.StartsWith(";TYPE:WALL-OUTER") ? 1 : roh.StartsWith(";TYPE:WALL-INNER") ? 2 : 0; inBahn = false; art = roh[6..].Trim() switch { "WALL-OUTER" => 0, "WALL-INNER" => 1, "SKIN" => 2, "FILL" => 3, _ => -1 }; }
                // Zählt die Stufe am Ende der jeweils vorigen Schicht.
                if (inSchicht && roh.StartsWith(";LAYER:")) luefterJeSchicht[luefter] = luefterJeSchicht.GetValueOrDefault(luefter) + 1;
                info.Kommentar(roh, ref inSchicht);
                continue;
            }

            var zeile = roh;
            int semikolon = zeile.IndexOf(';');
            if (semikolon >= 0) zeile = zeile[..semikolon];
            zeile = zeile.Trim();
            if (zeile.Length == 0) continue;
            // Bewegungen machen fast die ganze Datei aus. Gebraucht werden Tempo und Weg, und wo eine Wandbahn beginnt.
            if (zeile.StartsWith("G0 ")) { inBahn = false; Bewegung(zeile, false); continue; }
            if (zeile.StartsWith("G1 "))
            {
                Bewegung(zeile, true);
                if (wand > 0 && !inBahn && zeile.Contains('E') && (zeile.Contains('X') || zeile.Contains('Y')))
                {
                    inBahn = true;
                    if (wand == 1) aussen++; else innen++;
                }
                continue;
            }

            var teile = zeile.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double? s = Parameter(teile, 'S');
            switch (teile[0])
            {
                case "M104" or "M109":
                    s ??= Parameter(teile, 'R');
                    if (s is > 0)
                    {
                        info.DueseDruck = s;
                        info.DueseMaximum = Math.Max(info.DueseMaximum ?? 0, s.Value);
                        if (!inSchicht) info.DueseErsteSchicht = s;
                    }
                    break;
                case "M140" or "M190":
                    s ??= Parameter(teile, 'R');
                    if (s is > 0)
                    {
                        info.Bett = s;
                        if (teile[0] == "M190") bettGewartet = true;
                    }
                    break;
                case "M106":
                    luefter = s ?? 255;
                    if (schicht == 1) info.LuefterErsteSchicht = Math.Max(info.LuefterErsteSchicht ?? 0, Math.Round(luefter / 255 * 100));
                    break;
                case "M107":
                    luefter = 0;
                    break;
                case "G90": relativ = false; break;
                case "G91": relativ = true; break;
                case "G28": info.HatHoming = true; break;
                case "G29":
                    info.HatBettmessung = true;
                    if (!bettGewartet) info.MisstKaltesBett = true;
                    break;
            }
        }
        if (luefterJeSchicht.Count > 0) info.LuefterProzent = Math.Round(luefterJeSchicht.MaxBy(x => x.Value).Key / 255 * 100);
        (info.TempoAussenwand, info.TempoInnenwand, info.TempoFlaeche, info.TempoFuellung, info.TempoErsteSchicht) =
            (Eingestellt(wege[0]), Eingestellt(wege[1]), Eingestellt(wege[2]), Eingestellt(wege[3]), Eingestellt(wege[4]));
        info.WegInnenwand = wege[1].Where(w => w.Key >= info.TempoInnenwand).Sum(w => w.Value);
        info.ProfilAenderungen = LeseProfil(setting3.ToString());
        SchichtZaehlen();
        if (info.ProfilAenderungen.TryGetValue("wall_line_count", out var fest) && int.TryParse(fest, out var n)) info.Wandzahl = n;
        else if (waendeJeSchicht.Count > 0) (info.Wandzahl, info.WandzahlGeschaetzt) = (waendeJeSchicht.MaxBy(x => x.Value).Key, true);
        return info;
    }

    private static double? Eingestellt(Dictionary<double, double> wege)
    {
        double genug = wege.Values.Sum() * 0.03;
        return genug > 0 ? wege.Where(w => w.Value >= genug).Max(w => w.Key) : null;
    }

    private void Kommentar(string z, ref bool inSchicht)
    {
        if (z.StartsWith(";LAYER:")) { inSchicht = true; return; }
        if (z.StartsWith(";TYPE:") || z.StartsWith(";MESH:") || z.StartsWith(";TIME_ELAPSED:")) return;
        if (Wert(z, ";TIME:") is { } t) Druckzeit = TimeSpan.FromSeconds(t);
        else if (z.StartsWith(";Filament used:")) FilamentMeter = Wert(z.TrimEnd('m', ' '), ";Filament used:");
        else if (Wert(z, ";Layer height:") is { } h) Schichthoehe = h;
        else if (Wert(z, ";LAYER_COUNT:") is { } n) Schichten = (int)n;
        else if (Wert(z, ";MINX:") is { } a) MinX = a;
        else if (Wert(z, ";MINY:") is { } b) MinY = b;
        else if (Wert(z, ";MAXX:") is { } c) MaxX = c;
        else if (Wert(z, ";MAXY:") is { } d) MaxY = d;
        else if (Wert(z, ";MAXZ:") is { } e) MaxZ = e;
        else if (z.StartsWith(";TARGET_MACHINE.NAME:")) Zieldrucker = z[21..].Trim();
        else if (z.StartsWith(";Generated with ")) Slicer = z[16..].Trim();
    }

    private static double? Wert(string z, string praefix) =>
        z.StartsWith(praefix, StringComparison.Ordinal) && Zahl(z[praefix.Length..].Trim()) is { } v ? v : null;

    private static double? Parameter(string[] teile, char name)
    {
        foreach (var t in teile.Skip(1))
            if (t.Length > 1 && t[0] == name) return Zahl(t[1..]);
        return null;
    }

    // Cura schreibt bei leeren Dateien riesige Werte (2.14748e+06); die gelten als "unbekannt".
    private static double? Zahl(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && Math.Abs(v) < 2_000_000 ? v : null;

    private static Dictionary<string, string> LeseProfil(string text)
    {
        // Der Block ist JSON mit eingebetteten INI-Texten, dessen Zeilenumbrüche doppelt
        // maskiert sind. Gebraucht werden nur die Zeilen unter [values].
        var ergebnis = new Dictionary<string, string>();
        var klartext = text.Replace("\\\\n", "\n").Replace("\\n", "\n");
        foreach (Match block in Regex.Matches(klartext, @"\[values\]\n(.*?)(?=\n\[|""|$)", RegexOptions.Singleline))
            foreach (var zeile in block.Groups[1].Value.Split('\n'))
            {
                int gleich = zeile.IndexOf(" = ", StringComparison.Ordinal);
                if (gleich > 0) ergebnis[zeile[..gleich].Trim()] = zeile[(gleich + 3)..].Trim();
            }
        return ergebnis;
    }
}
