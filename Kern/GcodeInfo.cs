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
                if (roh.StartsWith(";LAYER:")) { SchichtZaehlen(); wand = 0; }
                else if (roh.StartsWith(";TYPE:")) { wand = roh.StartsWith(";TYPE:WALL-OUTER") ? 1 : roh.StartsWith(";TYPE:WALL-INNER") ? 2 : 0; inBahn = false; }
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
            // Bewegungen machen fast die ganze Datei aus. Gebraucht wird nur, wo eine Wandbahn beginnt.
            if (zeile.StartsWith("G0 ")) { inBahn = false; continue; }
            if (zeile.StartsWith("G1 "))
            {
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
                    break;
                case "M107":
                    luefter = 0;
                    break;
                case "G28": info.HatHoming = true; break;
                case "G29":
                    info.HatBettmessung = true;
                    if (!bettGewartet) info.MisstKaltesBett = true;
                    break;
            }
        }
        if (luefterJeSchicht.Count > 0) info.LuefterProzent = Math.Round(luefterJeSchicht.MaxBy(x => x.Value).Key / 255 * 100);
        info.ProfilAenderungen = LeseProfil(setting3.ToString());
        SchichtZaehlen();
        if (info.ProfilAenderungen.TryGetValue("wall_line_count", out var fest) && int.TryParse(fest, out var n)) info.Wandzahl = n;
        else if (waendeJeSchicht.Count > 0) (info.Wandzahl, info.WandzahlGeschaetzt) = (waendeJeSchicht.MaxBy(x => x.Value).Key, true);
        return info;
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
