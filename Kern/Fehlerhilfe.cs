using System.Text;
using System.Text.RegularExpressions;

namespace AshtaPrint.Kern;

/// <summary>Letzte Fehlermeldung aus OctoPrint. Folge ist "emergency", "disconnect" oder "cancel", wenn OctoPrint sie nennt.</summary>
public sealed record DruckerFehler(string Text, string? Folge);

/// <summary>Bekannte Fehlermeldung auf Deutsch. Muster stehen in Kleinbuchstaben, eines davon muss vorkommen.</summary>
public sealed record Fehlererklaerung(string Titel, string Beispiel, string[] Muster, string Bedeutung, string[] Schritte, bool Ausschalten = false);

/// <summary>
/// Erklärt Meldungen von Marlin und OctoPrint mit festen Texten, ganz ohne KI. Eine unbekannte
/// Meldung wird nicht geraten.
/// </summary>
public static partial class Fehlerhilfe
{
    private const string Sensorkabel = "Prüfe Stecker und Kabel des Temperaturfühlers, am Bauteil und auf der Hauptplatine.";
    private const string Heizkabel = "Prüfe, ob die Heizpatrone fest sitzt und ihre Kabel an der Hauptplatine festgeschraubt sind. Beim Bett gilt das für die Bettkabel.";

    // Die Reihenfolge zählt: Eine Meldung enthält oft mehrere Texte, der allgemeine Halt steht deshalb am Ende.
    public static IReadOnlyList<Fehlererklaerung> Bekannte { get; } =
    [
        new("Temperatur außer Kontrolle", "Thermal Runaway", ["runaway"],
            "Die Temperatur ist beim Heizen oder Halten weggelaufen, obwohl der Drucker nachgeregelt hat. Er hat zum Schutz vor Überhitzung abgeschaltet.",
            ["Prüfe, ob der Temperaturfühler fest an seinem Platz sitzt. Ein herausgerutschter Fühler ist gefährlich.", Heizkabel, "Sieh nach, ob der Bauteillüfter auf den Heizblock bläst oder die Silikonhülle fehlt.", "Drucke erst wieder, wenn die Ursache gefunden ist."], true),
        new("Aufheizen fehlgeschlagen", "Heating failed", ["heating failed"],
            "Düse oder Bett sind in der vorgesehenen Zeit nicht warm genug geworden.",
            [Heizkabel, "Prüfe, ob der Temperaturfühler fest sitzt.", "Beim Bett: Zugluft und ein kalter Raum verlängern das Aufheizen."], true),
        new("Temperaturmessung unglaubwürdig", "Thermal Malfunction", ["thermal malfunction", "temp malfunction"],
            "Der gemessene Wert hat sich nicht so verändert, wie es beim Heizen normal wäre. Der Drucker traut dem Fühler nicht mehr.",
            [Sensorkabel, "Prüfe, ob der Fühler fest sitzt."], true),
        new("Temperatur zu hoch gemessen", "MAXTEMP triggered", ["maxtemp"],
            "Der Fühler meldet mehr als die erlaubte Höchsttemperatur. Entweder ist es wirklich zu heiß, oder Fühler oder Kabel haben einen Kurzschluss.",
            ["Lass den Drucker ganz abkühlen, bevor du etwas anfasst.", Sensorkabel, "Tritt der Fehler auch kalt sofort nach dem Einschalten auf, ist meist der Fühler oder sein Kabel defekt."], true),
        new("Temperatur zu niedrig gemessen", "MINTEMP triggered", ["mintemp"],
            "Der Fühler meldet weniger als die erlaubte Mindesttemperatur. Meist ist sein Kabel unterbrochen oder ein Stecker lose. Selten ist der Raum wirklich so kalt.",
            [Sensorkabel, "Bewege das Kabel vorsichtig bei ausgeschaltetem Drucker und suche nach Knicken, vor allem an der Zugentlastung."], true),
        new("Zwei Temperaturfühler widersprechen sich", "Temperature difference between temp sensors is too high", ["temperature difference between temp sensors", "redundant temp"],
            "Der Drucker vergleicht zwei Fühler, und ihre Werte liegen zu weit auseinander. Die Heizung ist abgeschaltet.",
            [Sensorkabel, "Prüfe, ob beide Fühler fest sitzen."], true),
        new("Verbindung zu den Motortreibern gestört", "TMC CONNECTION ERROR", ["tmc connection error"],
            "Die Hauptplatine erreicht beim Start einen oder mehrere Motortreiber nicht. Oft hatten die Treiber noch keinen Strom, weil die Platine schon über USB lief.",
            ["Schalte den Drucker aus und zieh das USB-Kabel ab.", "Schalte zuerst den Netzschalter ein und stecke erst danach das USB-Kabel an.", "Bleibt die Meldung, können ein Treiber, sein Anschluss oder die Firmware die Ursache sein."]),
        new("Referenzfahrt fehlgeschlagen", "Homing Failed", ["homing failed"],
            "Der Drucker hat beim Anfahren der Nullpunkte (G28) einen Endschalter oder den Taster am Druckkopf nicht rechtzeitig ausgelöst.",
            ["Prüfe, ob sich alle Achsen bei ausgeschaltetem Drucker leicht von Hand bewegen lassen.", "Drücke die Endschalter von Hand. Sie müssen klicken, und die Stecker müssen fest sitzen.", "Bei einem Taster wie BLTouch: Der Stift muss frei aus- und einfahren und das Bett vor der Düse berühren."]),
        new("Bettvermessung fehlgeschlagen", "Probing Failed", ["probing failed"],
            "Der Taster hat beim Vermessen des Betts nicht oder an der falschen Stelle ausgelöst.",
            ["Prüfe, ob der Stift frei aus- und einfährt und sein Kabel fest sitzt.", "Reinige Bett und Stift.", "Liegt ein Messpunkt neben dem Bett, stimmt der eingetragene Abstand zwischen Taster und Düse nicht."]),
        new("Bettausgleich nicht aktiv", "Failed to enable Bed Leveling", ["failed to enable bed leveling"],
            "Der Startcode wollte ein gespeichertes Höhenprofil des Betts laden, aber es gibt keines oder es ist ungültig.",
            ["Vermiss das Bett neu (G29) und speichere es (M500).", "Oder lass im Startcode vor jedem Druck neu messen."]),
        new("Düse zu kalt für die Filamentförderung", "Hotend too cold", ["cold extrusion", "hotend too cold"],
            "Der Drucker sollte Filament fördern, die Düse ist aber noch zu kalt. Er verhindert das, damit nichts blockiert.",
            ["Heize die Düse zuerst auf die Temperatur deines Filaments.", "Kommt die Meldung im Druck, prüfe im Startcode, ob auf die Düse gewartet wird (M109)."]),
        new("Gespeicherte Einstellungen unlesbar", "Err: EEPROM Version", ["eeprom"],
            "Die im Drucker gespeicherten Einstellungen passen nicht zur Firmware oder sind beschädigt. Das ist nach einem Firmware-Update normal.",
            ["Lade die Vorgaben der Firmware (M502) und speichere sie (M500). Eigene Werte gehen dabei verloren.", "Trag danach eigene Werte neu ein, zum Beispiel Z-Offset und E-Steps."]),
        new("Problem mit der Speicherkarte", "No SD card", ["no sd card", "volume.init", "openroot", "workdir open", "open failed", "cannot open", "error writing to file"],
            "Der Drucker kann die SD-Karte oder eine Datei darauf nicht lesen.",
            ["Nimm die Karte heraus und stecke sie wieder ein.", "Prüfe die Karte am PC. Die meisten Drucker brauchen das Format FAT32.", "Benutze einen kurzen Dateinamen ohne Sonderzeichen."]),
        new("Drucker antwortet nicht mehr", "Too many consecutive timeouts, printer still connected and alive?", ["consecutive timeouts", "consecutive communication timeouts"],
            "OctoPrint hat mehrmals vergeblich auf eine Antwort gewartet und die Verbindung getrennt.",
            ["Sieh am Drucker nach, ob er läuft oder selbst eine Meldung zeigt.", "Prüfe das USB-Kabel, am besten mit einem kurzen, anderen Kabel.", "Prüfe das Netzteil des Raspberry Pi. OctoPrint warnt oben in der Leiste vor Unterspannung."]),
        new("Keine Verbindung zum Drucker", "No more candidates to test", ["no more candidates", "connection error, see terminal", "could not open port", "could not open serial"],
            "OctoPrint findet den Drucker nicht oder kann den Anschluss nicht öffnen.",
            ["Schalte den Drucker am Netzschalter ein und stecke dann das USB-Kabel an.", "Klicke in OctoPrint auf „Verbinden“, mit Anschluss und Baudrate auf AUTO.", "Probiere ein anderes USB-Kabel. Manche Kabel übertragen nur Strom."]),
        new("Datenübertragung gestört", "Printer keeps requesting line … again and again, communication stuck", ["keeps requesting line", "should resend line", "checksum", "line number is not last line"],
            "Zwischen Raspberry Pi und Drucker kommen Daten beschädigt an.",
            ["Benutze ein kurzes, gutes USB-Kabel und verlege es nicht neben Netz- und Motorkabeln.", "Prüfe das Netzteil des Raspberry Pi.", "Starte Drucker und OctoPrint neu."]),
        new("USB-Verbindung abgerissen", "SerialException", ["serialexception", "could not write to serial", "device disconnected", "device reports readiness to read"],
            "Die USB-Verbindung war plötzlich weg.",
            ["Prüfe, ob das USB-Kabel an beiden Enden fest sitzt.", "Sieh nach, ob der Drucker ausgegangen ist oder neu gestartet hat.", "Prüfe das Netzteil des Raspberry Pi."]),
        new("Not-Aus ausgelöst", "Closing serial port due to emergency stop M112", ["m112", "emergency stop"],
            "Jemand oder ein Programm hat den Not-Aus (M112) gesendet. Der Drucker hat alles abgeschaltet.",
            ["Kläre zuerst, warum der Not-Aus kam.", "Schalte den Drucker aus und wieder ein und verbinde OctoPrint neu."]),
        new("Drucker angehalten", "Printer halted. kill() called!", ["kill() called", "printer halted", "printer killed", "stopped due to errors", "killed."],
            "Der Drucker hat sich wegen eines schweren Fehlers selbst angehalten. Diese Meldung nennt den Grund nicht.",
            ["Sieh auf dem Display und im Terminal von OctoPrint nach der Meldung direkt davor und gib sie hier ein.", "Schalte den Drucker danach aus und wieder ein."]),
    ];

    /// <summary>Null, wenn die Meldung nicht bekannt ist.</summary>
    public static Fehlererklaerung? Finde(string meldung)
    {
        var text = Leerraum().Replace(meldung, " ").ToLowerInvariant();
        return Bekannte.FirstOrDefault(f => f.Muster.Any(text.Contains));
    }

    /// <summary>Welches Bauteil Marlin nennt, zum Beispiel "Heater_ID: bed" oder "Err: MAXTEMP: E1".</summary>
    public static string? Bauteil(string meldung)
    {
        var m = Heizung().Match(meldung);
        if (!m.Success) return null;
        var id = m.Groups[1].Value.ToLowerInvariant();
        return id switch
        {
            "bed" => "Heizbett",
            "chamber" => "Bauraumheizung",
            _ => "Düse",
        };
    }

    public static string Text(string meldung)
    {
        if (string.IsNullOrWhiteSpace(meldung))
            return "Gib die Meldung ein, die auf dem Drucker oder in OctoPrint steht, oder wähle eine aus der Liste.";
        if (Finde(meldung) is not { } f)
            return "Diese Meldung kennt AshtaPrint nicht, deshalb gibt es hier keine Vermutung dazu.\n\n" +
                   "Prüfe, ob sie genau so auf dem Display oder in OctoPrint steht. Im Terminal von OctoPrint findest du oft eine Zeile mehr dazu. " +
                   "Geht es um Hitze, Rauch oder Geruch, schalte den Drucker aus und zieh den Netzstecker.";

        var t = new StringBuilder(f.Titel);
        if (f.Ausschalten)
        {
            if (Bauteil(meldung) is { } b) t.Append($" ({b})");
            t.Append("\n\nSchalte den Drucker zuerst aus und zieh den Netzstecker, bevor du Kabel oder Fühler anfasst. Lass ihn abkühlen.");
        }
        t.Append("\n\nWas es bedeutet\n").Append(f.Bedeutung).Append("\n\nWas du prüfen kannst");
        for (int i = 0; i < f.Schritte.Length; i++) t.Append($"\n{i + 1}. {f.Schritte[i]}");
        return t.ToString();
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Leerraum();
    [GeneratedRegex(@"\b(bed|chamber|e\d)\b", RegexOptions.IgnoreCase)] private static partial Regex Heizung();
}
