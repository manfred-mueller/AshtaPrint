using System.Text;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public class VorschlagTests
{
    static Filament F(string n) => Filament.Vorgaben().Single(f => f.Name == n);
    static readonly Drucker Mk4 = Drucker.Vorgaben.Single(d => d.Name == "Prusa MK4S");

    /// <summary>Kleine Datei wie aus Cura. Jede Bahn ist 100 mm lang.</summary>
    static List<Befund> Pruefen(string filament, int duese = 230, int erste = 230, int bett = 75, int luefter = 102, int luefterErste = 0, int aussen = 20, int innen = 30,
        int fuellung = 40, int tempoErste = 15, int bahnen = 1, Drucker? d = null, string profil = "")
    {
        var b = new StringBuilder($";TIME:7200\n;MINX:5\n;MINY:5\n;MAXX:100\n;MAXY:50\n;MAXZ:10\nM140 S{bett}\nM190 S{bett}\nM109 S{erste}\nG28\nG29\nG90\n");
        for (int s = 0; s < 5; s++)
        {
            int V(int t) => (s == 0 ? tempoErste : t) * 60;
            b.Append($";LAYER:{s}\n{(s == 0 ? $"M106 S{luefterErste}" : $"M106 S{luefter}\nM104 S{duese}")}\nG0 F9000 X0 Y0\n;TYPE:WALL-OUTER\nG1 F{V(aussen)} X100 E1\n;TYPE:WALL-INNER\n");
            for (int i = 0; i < bahnen; i++) b.Append($"G0 F9000 X0\nG1 F{V(innen)} X100 E1\n");
            b.Append($";TYPE:FILL\nG1 F{V(fuellung)} X0 E2\nG1 F2700 E1\n");
        }
        if (profil.Length > 0) b.Append($$""";SETTING_3 {"extruder_quality": ["[values]\\n{{profil}}\\n"]}""");
        return Regeln.Pruefen(GcodeInfo.LesenAsync(new MemoryStream(Encoding.UTF8.GetBytes(b.ToString()))).Result, F(filament), d ?? Drucker.Ender3Pro);
    }

    static string? Rat(List<Befund> b, string titel) => b.Single(x => x.Titel.StartsWith(titel)).Vorschlag?.Kurz(false);

    [Fact]
    public void PETG_mit_215_Grad_nennt_Zahl_und_Menuepunkt()
    {
        var b = Pruefen("PETG", duese: 215);
        var w = Assert.Single(b, x => x.Stufe != Stufe.Ok);
        Assert.Equal((Stufe.Warnung, "Düse: 215 °C ist zu niedrig"), (w.Stufe, w.Titel));
        Assert.Equal("Material > Drucktemperatur: 230 °C", w.Vorschlag!.Kurz(false));
        Assert.Equal("Material > Printing Temperature: 230 °C", w.Vorschlag.Kurz(true));
        Assert.Equal("In Cura unter „Material“ bei „Drucktemperatur“ 230 °C einstellen, dann neu slicen.", w.Vorschlag.Satz(false, true));
    }

    [Fact]
    public void Bewaehrte_Werte_bleiben_ohne_Befund() =>
        Assert.All(Pruefen("PETG", duese: 225, erste: 225), x => Assert.Equal(Stufe.Ok, x.Stufe));

    [Fact]
    public void Erste_Schicht_und_Bett()
    {
        Assert.Equal("Material > Drucktemperatur erste Schicht: 225 °C", Rat(Pruefen("PETG", duese: 225, erste: 200), "Düse, erste Schicht"));
        Assert.Equal("Material > Temperatur Druckplatte: 75 °C", Rat(Pruefen("PETG", bett: 50), "Bett"));
        Assert.Equal("Material > Temperatur Druckplatte: 60 °C", Rat(Pruefen("PLA", 200, 200, bett: 75, luefter: 255), "Bett"));
    }

    [Fact]
    public void Vorschlag_bleibt_unter_der_Grenze_des_Druckers()
    {
        foreach (var f in Filament.Vorgaben())
            foreach (var d in Drucker.Vorgaben)
            {
                var b = Pruefen(f.Name, 300, 310, 130, d: d);
                Assert.All(b.Where(x => x.Vorschlag?.Einheit == "°C"), x =>
                {
                    bool bett = x.Vorschlag!.Feld == CuraFeld.Bett;
                    Assert.InRange(x.Vorschlag.Wert, bett ? f.BettVon : f.DueseVon, Math.Min(bett ? f.BettBis : f.DueseBis, (bett ? d.BettGrenze : d.DueseGrenze) ?? 999));
                });
                Assert.All(b.Where(x => x.Vorschlag is not null).GroupBy(x => x.Vorschlag!.Feld), g => Assert.Single(g.Select(x => x.Vorschlag!.Wert).Distinct()));
            }
        // ABS will mindestens 80 °C am Bett, dieser Drucker kann nur 60.
        Assert.Null(Rat(Pruefen("ABS", 240, 240, 100, d: Drucker.Vorgaben.Single(d => d.Name == "CR-10 S5")), "Bett soll"));
    }

    [Fact]
    public void Luefter()
    {
        Assert.Equal("Kühlung > Lüfterdrehzahl: 40 %", Rat(Pruefen("PETG", luefter: 255), "Lüfter läuft meist mit 100"));
        Assert.Equal("Kühlung > Lüfterdrehzahl: 100 %", Rat(Pruefen("PLA", 200, 200, 60, luefter: 51), "Lüfter läuft meist nur mit 20"));
        Assert.Equal("Kühlung > Anfängliche Lüfterdrehzahl: 0 %", Rat(Pruefen("PETG", luefterErste: 102), "Erste Schicht: Lüfter"));
    }

    [Fact]
    public void Tempo_nur_auf_einfachen_Druckern()
    {
        Assert.Equal("Geschwindigkeit > Druckgeschwindigkeit: 50 mm/s", Rat(Pruefen("PETG", aussen: 40, innen: 80, fuellung: 80), "Innenwand: 80"));
        Assert.Equal("Geschwindigkeit > Füllgeschwindigkeit: 50 mm/s", Rat(Pruefen("PETG", fuellung: 80, profil: "speed_infill = 80"), "Füllung: 80"));
        Assert.Equal("Geschwindigkeit > Geschwindigkeit der ersten Schicht: 20 mm/s", Rat(Pruefen("PETG", tempoErste: 40), "Erste Schicht: 40"));
        Assert.DoesNotContain(Pruefen("PETG", aussen: 170, innen: 200, fuellung: 200, tempoErste: 50, d: Mk4), x => x.Titel.Contains("mm/s"));
    }

    [Fact]
    public void Spartipp_steht_hinter_den_Warnungen()
    {
        // 4 Schichten mal 2000 Bahnen mal 100 mm: mit 20 statt 30 mm/s sind das 222 Minuten mehr.
        var b = Pruefen("PETG", duese: 215, innen: 20, bahnen: 2000);
        Assert.Equal(Stufe.Warnung, b[0].Stufe);
        var t = Assert.Single(b, x => x.Stufe == Stufe.Tipp);
        Assert.Equal("Zeit sparen: Innenwand mit 30 statt 20 mm/s", t.Titel);
        Assert.Contains("bis zu 3 h 40 min", t.Erklaerung);
        Assert.Equal("Geschwindigkeit > Geschwindigkeit Innenwand: 30 mm/s", t.Vorschlag!.Kurz(false));
        Assert.DoesNotContain(Pruefen("PETG", innen: 30, bahnen: 2000), x => x.Stufe == Stufe.Tipp);   // schon schneller als außen
        Assert.DoesNotContain(Pruefen("PETG", innen: 20, bahnen: 5), x => x.Stufe == Stufe.Tipp);      // lohnt nicht
        Assert.DoesNotContain(Pruefen("PETG", innen: 20, fuellung: 90, bahnen: 2000), x => x.Stufe == Stufe.Tipp);
    }

    [Fact]
    public async Task Eigenes_Filament_bekommt_die_Mitte_seines_Bereichs()
    {
        var g = await GcodeInfo.LesenAsync(new MemoryStream(Encoding.UTF8.GetBytes("M140 S60\nM109 S180\nG28\n;LAYER:0\n")));
        var b = Regeln.Pruefen(g, new Filament("Holz", 190, 220, 50, 70, 100), Drucker.Ender3Pro);
        Assert.Equal(205, b.Single(x => x.Titel.StartsWith("Düse: 180")).Vorschlag!.Wert);
    }

    [Fact]
    public void Sprache_aus_curacfg()
    {
        Assert.Equal("de_DE", CuraErweiterung.Sprache(["[cura]", "language = x", "[general]", "theme = a", "language = de_DE"]));
        Assert.Null(CuraErweiterung.Sprache(["[general]", "version = 7", "[cura]", "language = fr_FR"]));
    }
}
