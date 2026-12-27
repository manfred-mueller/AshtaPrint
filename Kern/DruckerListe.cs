namespace AshtaPrint.Kern;

/// <summary>
/// Drucker mit Marlin-Firmware, die OctoPrint per USB steuert. Klipper-Geräte, geschlossene Systeme und Delta-Drucker
/// fehlen mit Absicht. Bei Delta-Druckern liegt der Nullpunkt in der Bettmitte, das passt nicht zur Bauraum-Prüfung.
/// Nennen Quellen verschiedene Werte, gilt der kleinere. Bei älteren und einfachen Modellen sind wie beim Ender-3
/// vorsichtshalber nur 240 °C eingetragen, weil dort oft ein PTFE-Schlauch bis an die Düse reicht.
/// Werte vorhandener Einträge nicht ändern, sonst passen gespeicherte Einstellungen nicht mehr dazu.
/// </summary>
public static class DruckerListe
{
    public static IReadOnlyList<(string Hersteller, IReadOnlyList<Drucker> Modelle)> Gruppen { get; } =
    [
        ("Creality",
        [
            new("Ender-2 Pro", 165, 165, 180, 240, 80),
            new("Ender-3", 220, 220, 250, 240, 100),
            new("Ender-3 Pro", 220, 220, 250, 240, 100),
            new("Ender-3 V2", 220, 220, 250, 240, 100),
            new("Ender-3 Neo", 220, 220, 250, 240, 100),
            new("Ender-3 V2 Neo", 220, 220, 250, 240, 100),
            new("Ender-3 Max", 300, 300, 340, 240, 100),
            new("Ender-3 Max Neo", 300, 300, 320, 240, 100),
            new("Ender-3 S1", 220, 220, 270, 260, 100),
            new("Ender-3 S1 Plus", 300, 300, 300, 260, 100),
            new("Ender-3 S1 Pro", 220, 220, 270, 300, 110),
            new("Ender-3 V3 SE", 220, 220, 250, 260, 100),
            new("Ender-5", 220, 220, 300, 240, 100),
            new("Ender-5 Pro", 220, 220, 300, 240, 110),
            new("Ender-5 Plus", 350, 350, 400, 240, 100),
            new("Ender-5 S1", 220, 220, 280, 300, 110),
            new("Ender-6", 250, 250, 400, 240, 100),
            new("CR-6 SE", 235, 235, 250, 240, 100),
            new("CR-6 Max", 400, 400, 400, 240, 90),
            new("CR-10", 300, 300, 400, 240, 100),
            new("CR-10 Mini", 300, 220, 300, 240, 100),
            new("CR-10S", 300, 300, 400, 240, 100),
            new("CR-10 V2", 300, 300, 400, 240, 100),
            new("CR-10 V3", 300, 300, 400, 240, 100),
            new("CR-10S Pro", 300, 300, 400, 240, 100),
            new("CR-10S Pro V2", 300, 300, 400, 240, 100),
            new("CR-10 Max", 450, 450, 470, 240, 100),
            new("CR-10 S5", 500, 500, 500, 240, 60),
            new("CR-10 Smart Pro", 300, 300, 400, 300, 100),
            new("CR-20", 220, 220, 250, 240, 100),
            new("CR-20 Pro", 220, 220, 250, 240, 100),
            new("CR-200B", 200, 200, 200, 240, 100),
            new("CR-M4", 450, 450, 470, 300, 100),
            new("Sermoon D1", 280, 260, 310, 240, 100),
        ]),
        ("Prusa",
        [
            new("Prusa MINI", 180, 180, 180, 280, 100),
            new("Prusa MINI+", 180, 180, 180, 280, 100),
            new("Prusa i3 MK2", 250, 210, 200, 290, 100),
            new("Prusa i3 MK2.5S", 250, 210, 210, 290, 100),
            new("Prusa i3 MK3", 250, 210, 210, 290, 120),
            new("Prusa i3 MK3S", 250, 210, 210, 290, 120),
            new("Prusa i3 MK3S+", 250, 210, 210, 290, 120),
            new("Prusa MK3.5", 250, 210, 210, 290, 120),
            new("Prusa MK3.9", 250, 210, 210, 290, 120),
            new("Prusa MK4", 250, 210, 220, 290, 120),
            new("Prusa MK4S", 250, 210, 220, 290, 120),
            new("Prusa CORE One", 250, 220, 270, 290, 120),
            new("Prusa CORE One L", 300, 300, 330, 290, 120),
            new("Prusa XL", 360, 360, 360, 290, 120),
        ]),
        ("Anycubic",
        [
            new("Anycubic i3 Mega", 210, 210, 205, 240, 100),
            new("Anycubic i3 Mega S", 210, 210, 205, 240, 100),
            new("Anycubic Mega Pro", 210, 210, 205, 240, 100),
            new("Anycubic Mega X", 300, 300, 305, 240, 90),
            new("Anycubic Mega Zero 2.0", 220, 220, 250, 240, 100),
            new("Anycubic Chiron", 400, 400, 450, 240, 100),
            new("Anycubic 4Max Pro 2.0", 270, 205, 205, 240, 100),
            new("Anycubic Vyper", 245, 245, 260, 260, 110),
            new("Anycubic Kobra", 220, 220, 250, 260, 110),
            new("Anycubic Kobra Go", 220, 220, 250, 260, 110),
            new("Anycubic Kobra Neo", 220, 220, 250, 260, 110),
            new("Anycubic Kobra Plus", 300, 300, 350, 260, 100),
            new("Anycubic Kobra Max", 400, 400, 450, 260, 90),
            new("Anycubic Kobra 2", 220, 220, 250, 260, 110),
            new("Anycubic Kobra 2 Neo", 220, 220, 250, 260, 110),
        ]),
        ("Elegoo",
        [
            new("Elegoo Neptune 2", 220, 220, 250, 240, 100),
            new("Elegoo Neptune 2S", 220, 220, 250, 240, 100),
            new("Elegoo Neptune 3", 220, 220, 280, 260, 100),
            new("Elegoo Neptune 3 Pro", 225, 225, 280, 260, 100),
            new("Elegoo Neptune 3 Plus", 320, 320, 400, 260, 100),
            new("Elegoo Neptune 3 Max", 420, 420, 500, 260, 100),
        ]),
        ("Sovol",
        [
            new("Sovol SV01", 280, 240, 300, 240, 100),
            new("Sovol SV01 Pro", 280, 240, 300, 240, 110),
            new("Sovol SV02", 280, 240, 300, 240, 100),
            new("Sovol SV03", 350, 350, 400, 240, 100),
            new("Sovol SV04", 300, 300, 400, 260, 100),
            new("Sovol SV05", 220, 220, 300, 260, 100),
            new("Sovol SV06", 220, 220, 250, 300, 100),
            new("Sovol SV06 Plus", 300, 300, 340, 300, 100),
        ]),
        ("Artillery",
        [
            new("Artillery Genius", 220, 220, 250, 240, 100),
            new("Artillery Genius Pro", 220, 220, 250, 240, 100),
            new("Artillery Hornet", 220, 220, 250, 240, 100),
            new("Artillery Sidewinder X1", 300, 300, 400, 240, 100),
            new("Artillery Sidewinder X2", 300, 300, 400, 240, 100),
            new("Artillery Sidewinder X3 Pro", 240, 240, 260, 300, 100),
            new("Artillery Sidewinder X3 Plus", 300, 300, 400, 300, 100),
        ]),
        ("Voxelab",
        [
            new("Voxelab Aquila", 220, 220, 250, 240, 100),
            new("Voxelab Aquila C2", 220, 220, 250, 240, 100),
            new("Voxelab Aquila S2", 220, 220, 240, 300, 100),
            new("Voxelab Aquila X2", 220, 220, 250, 240, 100),
            new("Voxelab Aquila X3", 220, 220, 250, 250, 100),
            new("Voxelab Aquila D1", 235, 235, 250, 300, 110),
        ]),
        ("Anet",
        [
            new("Anet A6", 220, 220, 250, 240, 100),
            new("Anet A8", 220, 220, 240, 240, 100),
            new("Anet A8 Plus", 300, 300, 350, 240, 90),
            new("Anet E10", 220, 270, 300, 240, 100),
            new("Anet ET4", 220, 220, 250, 240, 100),
            new("Anet ET4 Pro", 220, 220, 250, 240, 100),
            new("Anet ET5", 300, 300, 400, 240, 100),
        ]),
        ("BIQU",
        [
            new("BIQU B1", 235, 235, 270, 240, 100),
            new("BIQU B1 SE Plus", 310, 310, 340, 240, 100),
            new("BIQU BX", 250, 250, 250, 260, 100),
        ]),
        ("Eryone",
        [
            new("Eryone ER-20", 250, 220, 200, 240, 100),
        ]),
        ("Geeetech",
        [
            new("Geeetech A10", 220, 220, 260, 240, 100),
            new("Geeetech A20", 255, 255, 255, 240, 100),
            new("Geeetech A30", 320, 320, 300, 240, 90),
            new("Geeetech Mizar S", 255, 255, 260, 240, 110),
        ]),
        ("JGMaker",
        [
            new("JGMaker A5S", 305, 305, 320, 240, 100),
            new("JGMaker Magic", 220, 220, 250, 240, 110),
        ]),
        ("Kingroon",
        [
            new("Kingroon KP3S", 180, 180, 180, 240, 110),
            new("Kingroon KP3S 3.0", 180, 180, 180, 240, 110),
            new("Kingroon KP3S Pro", 200, 200, 200, 240, 100),
        ]),
        ("Longer",
        [
            new("Longer LK4 Pro", 220, 220, 250, 240, 100),
            new("Longer LK5 Pro", 300, 300, 400, 240, 100),
        ]),
        ("LulzBot",
        [
            new("LulzBot Mini", 152, 152, 158, 280, 100),
            new("LulzBot Mini 2", 160, 160, 180, 300, 120),
            new("LulzBot TAZ 5", 298, 275, 250, 300, 120),
            new("LulzBot TAZ 6", 280, 280, 250, 280, 100),
            new("LulzBot TAZ Workhorse", 280, 280, 285, 290, 120),
            new("LulzBot TAZ Pro", 280, 280, 285, 290, 120),
            new("LulzBot TAZ SideKick 289", 162, 162, 181, 290, 120),
        ]),
        ("Monoprice",
        [
            new("Monoprice Select Mini V2", 120, 120, 120, 240, 60),
            new("Monoprice Maker Select V2.1", 200, 200, 175, 240, 100),
            new("Monoprice Maker Select Plus", 200, 200, 180, 240, 70),
            new("Monoprice MP10", 300, 300, 400, 240, 110),
        ]),
        ("Sunlu",
        [
            new("Sunlu S8", 310, 310, 400, 240, 110),
        ]),
        ("Tronxy",
        [
            new("Tronxy XY-2 Pro", 255, 255, 260, 240, 100),
            new("Tronxy X5SA", 330, 330, 400, 240, 100),
            new("Tronxy X5SA Pro", 330, 330, 400, 240, 100),
            new("Tronxy X5SA Pro 400", 400, 400, 400, 240, 100),
        ]),
        ("Two Trees",
        [
            new("Two Trees Bluer", 235, 235, 280, 240, 100),
            new("Two Trees Sapphire Pro", 235, 235, 235, 240, 100),
            new("Two Trees Sapphire Plus", 300, 300, 330, 240, 100),
        ]),
        ("Wanhao",
        [
            new("Wanhao Duplicator i3", 200, 200, 180, 240, 100),
            new("Wanhao Duplicator 9 MK2", 300, 300, 400, 240, 100),
            new("Wanhao Duplicator 12/230", 230, 230, 250, 240, 100),
        ]),
    ];

    /// <summary>Alle Modelle, bei denen jedes Wort der Suche im Namen oder Hersteller vorkommt. Leerzeichen und Striche im Namen sind egal.</summary>
    public static IEnumerable<(string Hersteller, Drucker Modell)> Suche(string text)
    {
        static string Glatt(string s) => new([.. s.Where(c => char.IsLetterOrDigit(c) || c is '+' or '.')]);
        var worte = text.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries).Select(Glatt).ToList();
        return from g in Gruppen
               from m in g.Modelle
               let ziel = Glatt(g.Hersteller + m.Name)
               where worte.All(w => ziel.Contains(w, StringComparison.OrdinalIgnoreCase))
               select (g.Hersteller, m);
    }
}
