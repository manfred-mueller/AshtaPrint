using System.Globalization;

namespace AshtaPrint.Kern;

/// <summary>Eine Einstellung in Cura, mit den Namen aus der deutschen und der englischen Oberfläche (Stand Cura 5.14.1).</summary>
public sealed record CuraFeld(string Schluessel, string GruppeDe, string NameDe, string GruppeEn, string NameEn)
{
    /// <summary>Diese Felder zeigt Cura auch in der Ansicht „Basis“.</summary>
    public bool ImmerSichtbar => Schluessel is "material_print_temperature" or "material_bed_temperature" or "cool_fan_speed" or "speed_print";

    public static readonly CuraFeld
        Duese = new("material_print_temperature", "Material", "Drucktemperatur", "Material", "Printing Temperature"),
        DueseErste = new("material_print_temperature_layer_0", "Material", "Drucktemperatur erste Schicht", "Material", "Printing Temperature Initial Layer"),
        Bett = new("material_bed_temperature", "Material", "Temperatur Druckplatte", "Material", "Build Plate Temperature"),
        Luefter = new("cool_fan_speed", "Kühlung", "Lüfterdrehzahl", "Cooling", "Fan Speed"),
        LuefterErste = new("cool_fan_speed_0", "Kühlung", "Anfängliche Lüfterdrehzahl", "Cooling", "Initial Fan Speed"),
        Tempo = new("speed_print", "Geschwindigkeit", "Druckgeschwindigkeit", "Speed", "Print Speed"),
        TempoErste = new("speed_layer_0", "Geschwindigkeit", "Geschwindigkeit der ersten Schicht", "Speed", "Initial Layer Speed"),
        TempoAussen = new("speed_wall_0", "Geschwindigkeit", "Geschwindigkeit Außenwand", "Speed", "Outer Wall Speed"),
        TempoInnen = new("speed_wall_x", "Geschwindigkeit", "Geschwindigkeit Innenwand", "Speed", "Inner Wall Speed"),
        TempoFlaeche = new("speed_topbottom", "Geschwindigkeit", "Geschwindigkeit obere/untere Schicht", "Speed", "Top/Bottom Speed"),
        TempoFuellung = new("speed_infill", "Geschwindigkeit", "Füllgeschwindigkeit", "Speed", "Infill Speed");
}

/// <summary>Was der Benutzer einstellen soll: genau ein Feld und ein Wert.</summary>
public sealed record Vorschlag(CuraFeld Feld, double Wert, string Einheit)
{
    private string Zahl => $"{Wert.ToString("0.##", CultureInfo.GetCultureInfo("de-DE"))} {Einheit}";

    /// <summary>Für die Liste: „Material > Drucktemperatur: 230 °C“.</summary>
    public string Kurz(bool englisch) => $"{(englisch ? Feld.GruppeEn : Feld.GruppeDe)} > {(englisch ? Feld.NameEn : Feld.NameDe)}: {Zahl}";

    /// <param name="cura">False, wenn die Datei aus einem anderen Slicer kommt. Dort heißen die Felder anders.</param>
    public string Satz(bool englisch, bool cura) => cura
        ? $"In Cura unter „{(englisch ? Feld.GruppeEn : Feld.GruppeDe)}“ bei „{(englisch ? Feld.NameEn : Feld.NameDe)}“ {Zahl} einstellen, dann neu slicen.{(Feld.ImmerSichtbar ? "" : " Siehst du das Feld nicht, tippe seinen Namen oben in die Suche der Einstellungen.")}"
        : $"In deinem Slicer {Zahl} einstellen (in Cura heißt das Feld „{(englisch ? Feld.NameEn : Feld.NameDe)}“), dann neu slicen.";
}

/// <summary>
/// Werte, mit denen ein Druck meist gelingt. Sie liegen in den Angaben der Hersteller (Stand Dezember 2026):
/// PETG: Polymaker 230 bis 240 °C, Bett 70 bis 80 °C, 30 bis 50 mm/s; Prusa halbe Lüfterstufe, zu Beginn aus; Cura Lüfter 20 bis 50 %.
/// PLA: Creality 200 °C, 50 bis 60 mm/s; Cura Bett 55 bis 60 °C, Lüfter 100 %.
/// TPU: Creality 225 °C, Bett 50 °C, 15 mm/s; Cura Lüfter meist 20 bis 50 %.
/// ABS: Creality 250 °C, Bett 100 °C, 50 bis 60 mm/s, Lüfter aus; Cura 230 bis 260 °C, Lüfter 2 bis 20 %.
/// </summary>
/// <param name="LuefterMin">Darunter ist es zu wenig Luft. 0, wenn das Filament auch ohne Lüfter geht.</param>
/// <param name="TempoMax">mm/s auf einfachen Druckern, siehe <see cref="Regeln.IstEinfach"/>.</param>
public sealed record Richtwert(double Duese, double Bett, double Luefter, double LuefterMin, double TempoMax)
{
    public static Richtwert? Fuer(string filament) => filament.ToUpperInvariant() switch
    {
        "PETG" => new(230, 75, 40, 0, 50),
        "PLA" => new(200, 60, 100, 50, 60),
        "TPU" => new(225, 50, 50, 0, 40),
        "ABS" => new(240, 100, 10, 0, 60),
        _ => null,
    };
}
