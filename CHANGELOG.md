# Changelog

## [0.12.0] - 2026-12-31

### Features
- **Mit Cura verbinden.** Die mitgelieferte Erweiterung bringt den Knopf „Mit AshtaPrint prüfen“ in Cura. Er übergibt die fertige Druckdatei, und AshtaPrint prüft sie sofort. Die Einrichtung steht unter „Datei > Mit Cura verbinden …“.
- **G-Code-Dateien per Doppelklick.** Das Setup verknüpft `.gcode` und `.gco` auf Wunsch mit AshtaPrint, das sie dann gleich prüft. Öffnet schon ein anderes Programm diese Dateien, ist der Haken nicht gesetzt.
- **Fertig gegen …** Während des Drucks steht im Tab „Drucken“ die Uhrzeit, zu der er fertig sein soll. Sie rechnet mit den Zeiten, die Cura je Schicht vorhersagt, und mit dem echten Tempo deines Druckers. Der laufende Druck und die geprüfte Datei sind jetzt klar beschriftet.
- **Sagt, was zu ändern ist.** Passt die Temperatur von Düse, erster Schicht oder Bett nicht, steht daneben der passende Wert und wo du ihn in Cura findest, zum Beispiel „Material > Drucktemperatur: 230 °C“. Ist Cura auf Englisch, stehen dort die englischen Namen.
- **Lüfter und Tempo geprüft.** AshtaPrint liest beides aus der Druckdatei, auch für die erste Schicht. Das Tempo prüft es nur bei einfachen Druckern bis 240 °C, neuere schaffen sehr unterschiedlich viel. Lässt sich ohne sichtbaren Nachteil Zeit sparen, steht das als eigener Tipp unter den Warnungen.
- **Fehlermeldungen auf Deutsch.** Bisher kamen an manchen Stellen englische Texte von Windows und .NET durch, zum Beispiel wenn OctoPrint nicht rechtzeitig antwortet.
- **Klarere Namen.** Der Tab „Assistent“ heißt jetzt „Drucken“, der Tab „KI“ heißt „KI-Assistent“.
- **KI-Antworten gekennzeichnet.** Über jeder Antwort im Tab „KI-Assistent“ steht, dass sie von Google Gemini erzeugt ist und Fehler enthalten kann.
- **Buildnummer.** Unter „Über AshtaPrint“ steht hinter der Version eine Buildnummer. So lassen sich Testfassungen derselben Version unterscheiden.
- **Einrichtungshilfe.** Fehlt Cura, die Erweiterung darin oder die Verbindung zu OctoPrint, hilft beim Start ein Fenster weiter. Auf Klick installiert es Cura mit WinGet oder öffnet eine Anleitung für OctoPrint. Es lässt sich abschalten und steht jederzeit unter „Hilfe“.
- **Hochladen und drucken.** Eine geprüfte Datei vom PC geht mit einem Klick zu OctoPrint. „Hochladen und drucken …“ startet auch den Druck, aber erst nach einer Rückfrage. Hochgeladen wird genau die Datei, die geprüft wurde. Liegt sie schon auf dem Pi, startet „Drucken …“ sie ohne erneutes Hochladen.
- **Menü am Drucker.** Mit einer passenden Marlin-Firmware gibt es am Display das Menü „AshtaPrint“: alles ausschalten, den Druck als gut oder schlecht ins Tagebuch eintragen und ein Foto machen. Dazu zeigt das Display Fortschritt und Restzeit aus AshtaPrint. Ohne diese Firmware bleibt alles wie bisher.
- **Kameras steuern mit AshtaCam.** AshtaCam gehört jetzt zu AshtaPrint. Es findet Netzwerkkameras und USB-Webcams selbst, schaltet Kameras mit yi-hack und richtet mehrere gemeinsam ein. Bilder lassen sich dort drehen, zuschneiden und stellenweise schwärzen. Du öffnest es im Tab „Kameras“ oder als eigenes Programm. Das Setup installiert es auf Wunsch mit, später geht das mit einem Klick im Reiter „AshtaCam“.

### Änderungen
- **Offene Programme.** Das Setup erkennt und schließt auch ein geöffnetes AshtaCam, bevor es dieses erneuert. Beim Deinstallieren werden AshtaPrint und AshtaCam vorher geschlossen.
- **AshtaPrint läuft je Windows-Benutzer nur noch einmal.** Ein zweiter Start holt das offene Fenster nach vorn.

## [0.11.0] - 2026-12-30

### Features
- **Alles ausschalten.** Der neue Knopf im Tab „Drucken“ schaltet die Heizungen aus, wartet, bis die Düse unter 50 °C ist, fährt den Raspberry Pi herunter und schaltet danach die gewählten Steckdosen aus. Auf Wunsch passiert das von selbst, wenn der laufende Druck fertig ist. Läuft ein Druck oder antwortet der Pi noch, bleibt der Strom an.
- **Steckdosen von Shelly.** Es gehen Steckdosen und Leisten ab der zweiten Generation, bei Leisten jede Dose einzeln und ohne Cloud. Ohne Steckdose fährt AshtaPrint nur den Pi herunter. Der OctoPrint-Benutzer braucht dafür die Rechte „System“ und „Steuerung“.

## [0.10.0] - 2026-12-29

### Features
- **Livebild direkt in AshtaPrint.** Der neue Tab „Kameras“ zeigt die ausgewählten Livebilder nebeneinander, ohne VLC. Ein Doppelklick macht ein Bild groß und wieder klein, „Eigenes Fenster“ löst es heraus. Die Bilder laufen nur, solange der Tab zu sehen ist. In den Tabs „KI“ und „Tagebuch“ öffnet der Knopf „Livebild“ dasselbe Fenster.
- **Für fast alle Kameras.** Das Livebild geht mit der OctoPrint-Kamera und mit jeder Kamera, bei der ein Livebild eingetragen ist (H.264 oder JPG). Benutzer und Passwort nimmt AshtaPrint aus den Kamera-Einstellungen. Drehung, Zuschnitt und ausgeblendete Bereiche gelten auch im Livebild. Reißt die Verbindung ab, verbindet es sich neu.
- **go2rtc liegt bei.** Das Livebild verwendet das freie Programm [go2rtc](https://github.com/AlexxIT/go2rtc) (MIT-Lizenz). Es läuft nur, solange ein Livebild offen ist, und ist nur auf deinem PC erreichbar.

### Änderungen
- **„In VLC öffnen“ steht jetzt unter „Kameras …“** neben der Adresse des Livebilds. Das hilft bei Kameras, die H.265 senden.

## [0.9.0] - 2026-12-29

Enthält auch alles aus 0.8.0, das nicht einzeln erschienen ist.

### Features
- **Weitere Kameras.** Unter „Kameras …“ trägst du beliebig viele Netzwerkkameras ein, die ein Einzelbild per http liefern, auf Wunsch mit Benutzer und Passwort. Windows speichert das Passwort verschlüsselt.
- **Bild zuschneiden und ausblenden.** Für jede Kamera ziehst du mit der Maus auf, was vom Bild bleibt und was schwarz wird. Das gilt für die KI und das Tagebuch. Kopfüber montierte Kameras lassen sich drehen.
- **Livebild in VLC.** Ist das Livebild einer Kamera eingetragen, öffnet es ein Klick im installierten VLC.
- **Verständliche Einstellungen.** Im Tagebuch und in der Anfrage an die KI steht „Haftung: Brim“ statt „adhesion_type: brim“. Das gilt für 185 Einstellungen aus Cura, seltene behalten ihren Namen.
- **Startcheck.** Der neue Knopf im Tab „Assistent“ rechnet vor langen Drucken aus, ob das Filament auf der Rolle reicht und wann der Druck fertig ist. Dazu kommt eine kurze Liste zum Abhaken: Bett, Riemen und Halterungen, Filament, Kabel, Düse, erste Schicht. Das geht ohne KI.
- **Kamerabild auf Knopfdruck.** Im Tab „KI“ und im Tagebuch holt „Kamerabild“ ein aktuelles Bild der gewählten Kamera, bei der OctoPrint-Kamera gleich richtig gedreht. An die KI geht es wie bisher erst mit „An Gemini senden“.
- **Drucktagebuch.** Der neue Tab „Tagebuch“ hält zu jedem Druck Einstellungen, Foto, Ergebnis und Notiz fest. Alles bleibt auf deinem PC. Auf Wunsch gehen Einstellungen und Notizen bewerteter Drucke als Erfahrung mit an die KI, sichtbar in der Vorschau.

## [0.7.0] - 2026-12-27

### Features
- **134 Drucker von 20 Herstellern.** Die Auswahl öffnet ein eigenes Fenster, nach Hersteller sortiert und mit Suchfeld. Bauraum und Höchsttemperaturen stehen gleich daneben. Aufgenommen sind Modelle, die OctoPrint per USB steuern kann.

## [0.6.0] - 2026-12-27

### Features
- **Fehler erklären.** Der neue Knopf im Tab „Assistent“ (auch unter „Hilfe“) übernimmt die letzte Fehlermeldung aus OctoPrint und sagt auf Deutsch, was sie bedeutet und was du prüfen kannst. Meldungen vom Drucker-Display lassen sich eintippen oder aus einer Liste wählen. Das geht ohne KI.
- **Mehr Drucker.** Zwölf gängige Modelle von Creality, Prusa, Anycubic, Elegoo und Sovol stehen zur Auswahl. Für alle anderen gibt es „Eigener Drucker …“.
- **TPU und ABS.** Beide Materialien haben eigene Temperaturbereiche und kurze Tipps.
- **Bett-Temperatur geprüft.** AshtaPrint warnt, wenn eine Datei das Bett heißer will, als der Drucker kann.
- **Logo statt grauem Kasten.** Bis OctoPrint geladen ist, zeigt der Tab „OctoPrint“ das AshtaPrint-Logo mit „Suche OctoPrint …“. Ist OctoPrint nicht erreichbar, steht das dort, und AshtaPrint versucht es alle paar Sekunden erneut.

## [0.5.0] - 2026-12-27

### Features
- **Logo und Programmsymbol.** Ein Kalmar mit acht Armen, zwei Fangarme halten den KI-Funken.
- **Upload-Zeitpunkt in der Druckliste.** Kennt OctoPrint zu einer Datei keinen Druck, steht dort, wann sie hochgeladen wurde.
- **Menü.** „Datei → Beenden“ und „Hilfe → Über AshtaPrint“ mit Version, Lizenz und Links.

### Änderungen
- **SmartScreen ist im Tab „OctoPrint“ aus.** Der Tab prüft keine Adressen mehr bei Microsoft. Links nach außen öffnen sich im normalen Browser.

## [0.4.0] - 2026-12-27

### Features
- **Druck vom Pi auswählen.** Der Tab „KI“ zeigt die Dateien aus OctoPrint. Einstellungen und Wandzahl des gewählten Drucks gehen mit an die KI.

## [0.3.0] - 2026-12-27

### Features
- **Fotos direkt vom USB-Handy ziehen.**
- **Bruch-Warnung auch aus der KI-Antwort.** Vorher erschien sie nur, wenn der Bruch im eigenen Text stand.

## [0.2.0] - 2026-12-27

### Features
- **Tab „KI“.** Google Gemini beurteilt ein Foto des Drucks und schlägt genau eine Änderung vor. Feste Regeln prüfen den Vorschlag.

## [0.1.0] - 2026-12-27

### Features
- **OctoPrint-Ansicht und G-Code-Prüfung.**
