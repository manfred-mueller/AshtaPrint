<p align="center"><img src="Bilder/logo.svg" width="260" alt="AshtaPrint: Kalmar mit acht Armen, zwei Fangarme halten einen Funken"></p>

# AshtaPrint

Windows-Programm, kompatibel mit OctoPrint: Es zeigt den Drucker an und prüft G-Code vor dem Druck mit festen Regeln.
Zur Auswahl stehen 134 Drucker von 20 Herstellern und die Materialien PLA, PETG, TPU und ABS. Andere Drucker trägst du unter „Eigener Drucker …“ ein.
Meldet der Drucker einen Fehler, sagt „Fehler erklären …“ auf Deutsch, was er bedeutet und was du prüfen kannst. Das geht ohne KI.
Vor langen Drucken rechnet der „Startcheck“ aus, ob das Filament reicht und wann der Druck fertig ist, und führt dich durch eine kurze Liste zum Abhaken. Im Tab „Tagebuch“ hältst du Einstellungen, Foto, Ergebnis und Notiz je Druck fest. Das Tagebuch liegt nur auf deinem PC, unter `%LocalAppData%\AshtaPrint\Tagebuch`.
Aus Cura kommt die Druckdatei [mit einem Klick zur Prüfung](#mit-cura-verbinden) und von dort weiter zu OctoPrint.
Die KI liest nur mit und löst am Drucker nichts aus. Auch AshtaPrint selbst tut das nur an zwei Stellen, die du selbst auslöst: [„Hochladen und drucken …“](#hochladen-und-drucken) und [„Alles ausschalten …“](#alles-ausschalten). Im Tab „OctoPrint“ siehst du die normale OctoPrint-Oberfläche. Dort bedienst du den Drucker wie gewohnt selbst, auch mit „Drucken“ und „Abbruch“. Microsoft Defender SmartScreen ist in diesem Tab ausgeschaltet, Links nach außen öffnen sich in deinem normalen Browser.

Im Tab „KI-Assistent“ beurteilt Google Gemini auf Wunsch das Foto eines Testdrucks und schlägt genau eine Änderung vor.
Dafür brauchst du einen [eigenen Schlüssel aus Google AI Studio](#eigenen-gemini-schlüssel-einrichten). Wählst du den passenden Druck aus der Liste vom Pi, kennt die KI auch deine Einstellungen. Gesendet wird erst auf Klick und nur, was die Vorschau zeigt.
Fotos kannst du hineinziehen, auch direkt von einem per USB angeschlossenen Handy. Sie werden vorher verkleinert und von Metadaten wie dem Aufnahmeort befreit. Hat dein OctoPrint eine Kamera, holt „Kamerabild“ das aktuelle Bild mit einem Klick. [Weitere Kameras](#weitere-kameras-einrichten) gehen auch.
Auf Wunsch sendest du Einstellungen und Notizen bewerteter Drucke aus dem Tagebuch mit, damit die KI weiß, was bei dir funktioniert. Das ist ab Werk aus.

**[Neueste Version herunterladen](https://github.com/manfred-mueller/AshtaPrint/releases/latest)** (64-Bit-Windows) · [Webseite](https://manfred-mueller.org/AshtaPrint/)

## Erste Schritte

Du brauchst einen PC mit 64-Bit-Windows und ein laufendes OctoPrint im selben Netzwerk, zum Beispiel OctoPi auf einem Raspberry Pi.

**Installieren**

1. Lade unter [Neueste Version](https://github.com/manfred-mueller/AshtaPrint/releases/latest) die Datei `AshtaPrint-Setup-….exe` herunter.
2. Starte sie und folge dem Setup. Es braucht Administratorrechte, weil AshtaPrint für alle Benutzer installiert wird.
3. Mit dem Haken **AshtaCam mitinstallieren** kommt das Programm zum [Steuern von Kameras](#kameras-steuern-mit-ashtacam) gleich mit.

Beim ersten Start zeigt die **Einrichtungshilfe**, ob Cura und OctoPrint bereit sind, und hilft beim fehlenden Teil weiter. Du findest sie später unter **Hilfe > Einrichtungshilfe …**.

**Mit OctoPrint verbinden**

1. Starte AshtaPrint. Nutzt du OctoPi mit den üblichen Einstellungen, erscheint im Tab „OctoPrint“ gleich die gewohnte Oberfläche.
2. Öffne den Tab „Drucken“. Bei „OctoPrint-Adresse“ steht `http://octopi.local`. Rufst du OctoPrint im Browser unter einer anderen Adresse auf, trage diese ein.
3. Klicke auf **Verbinden**. In deinem Browser öffnet sich eine Seite von OctoPrint. Melde dich dort an, falls nötig, und erlaube AshtaPrint den Zugriff.
4. Zeigt der Tab „Drucken“ danach den Zustand und die Temperaturen des Druckers, bist du verbunden. Das machst du nur einmal, AshtaPrint merkt sich die Verbindung.

**Die erste Datei prüfen**

1. Wähle im Tab „Drucken“ deinen Drucker und dein Filament.
2. Klicke auf **Datei vom PC prüfen …** oder ziehe eine G-Code-Datei in das Fenster. Hast du in OctoPrint schon eine Datei gewählt, nimm **Gewählte Datei in OctoPrint prüfen**.
3. Steht dort eine Warnung, nennt die rechte Spalte den passenden Wert und wo du ihn in Cura einträgst. Klickst du auf eine Zeile, steht darunter, was sie bedeutet. Ein **Tipp** ist kein Fehler, er spart zum Beispiel nur Zeit.

Die Werte sind Richtwerte nach Angaben von Herstellern. Steht auf deiner Rolle etwas anderes, gilt das Etikett.

Mit einem Doppelklick auf eine `.gcode`-Datei geht es noch schneller. Das Setup bietet dafür einen Haken an. Öffnet Windows danach weiter ein anderes Programm, hilft **Datei > G-Code-Dateien immer mit AshtaPrint öffnen …**.

**Vor einem langen Druck**

1. Prüfe die Datei wie oben und klicke auf **Startcheck …**.
2. Wiege die Rolle samt Spule und trage das Gewicht ein. AshtaPrint sagt dir, ob das Filament reicht.
3. Hake die Liste ab. Den Druck startest du danach selbst, in OctoPrint oder mit **Hochladen und drucken …**.

**Wenn „Kein Kontakt zu OctoPrint“ erscheint**

- Ist der Raspberry Pi eingeschaltet? Nach dem Einschalten braucht er etwas Zeit, AshtaPrint versucht es von selbst weiter.
- Lässt sich OctoPrint im Browser unter derselben Adresse öffnen? Falls nicht, hilft oft die IP-Adresse des Pi statt des Namens, zum Beispiel `http://192.168.178.50`. Du findest sie in der Geräteliste deines Routers.

## Hochladen und drucken

Hast du eine Datei vom PC geprüft, schickt **Hochladen** sie zu OctoPrint. **Hochladen und drucken …** startet danach auch den Druck. Vorher fragt AshtaPrint nach, ob das Bett leer und das Filament eingelegt ist. Der Knopf geht nur, wenn der Drucker bereit ist. Ist der Druck gestartet, wechselt AshtaPrint in den Tab „OctoPrint“.

Liegt die Datei schon auf dem Pi, heißen die Knöpfe „Hochgeladen“ und **Drucken …**. So lädst du während eines Drucks schon die nächste Datei hoch und startest sie später. Wurde sie auf dem Pi gelöscht oder ersetzt, startet AshtaPrint sie nicht.

Während des Drucks steht oben, wann er ungefähr fertig ist. Bei Dateien aus Cura rechnet AshtaPrint mit den Zeiten je Schicht und dem echten Tempo deines Druckers. Fehlen diese Zeiten oder ist die Datei größer als 50 MB, nimmt es die Schätzung von OctoPrint, die viel ungenauer sein kann. Im Tab „OctoPrint“ kann deshalb eine andere Restzeit stehen.

**Rechte in OctoPrint:** Der Benutzer, mit dem AshtaPrint verbunden ist, braucht das Recht „File Upload“, zum Drucken auch „Print“ und „File Select“ und zum Überschreiben „File Delete“. Administratoren haben alle.

## Mit Cura verbinden

Mit der mitgelieferten Erweiterung gibt [UltiMaker Cura](https://ultimaker.com/software/ultimaker-cura/) (ab Version 5) die fertige Druckdatei direkt an AshtaPrint. Du richtest sie einmal ein:

1. Öffne Cura.
2. Klicke in AshtaPrint auf **Datei > Mit Cura verbinden …** und dann auf **Datei zeigen**.
3. Ziehe die Datei `AshtaPrint.curapackage` in das Cura-Fenster.
4. Beende Cura und starte es neu.

Nach dem Slicen klickst du in Cura auf den kleinen Pfeil neben dem blauen Knopf und wählst **Mit AshtaPrint prüfen**. AshtaPrint öffnet sich mit dem Ergebnis. Wähle dort einmal das passende Filament aus, Cura übergibt nur die Druckdatei.

## Eigenen Gemini-Schlüssel einrichten

Den Schlüssel brauchst du nur für den Tab „KI-Assistent“. Alles andere geht ohne.

1. Öffne [Google AI Studio, Seite „API Keys“](https://aistudio.google.com/apikey) und melde dich mit deinem Google-Konto an. Google verlangt ein Mindestalter von 18 Jahren.
2. Bestätige die Nutzungsbedingungen. Neue Nutzer bekommen dabei automatisch ein Projekt und einen Schlüssel. Sonst klicke auf **Create API key**.
3. Kopiere den Schlüssel.
4. Klicke in AshtaPrint im Tab „KI-Assistent“ auf **Schlüssel …**, füge ihn ein und klicke auf **Speichern**.

Windows speichert den Schlüssel verschlüsselt für dein Benutzerkonto. Behandle ihn wie ein Passwort: nicht weitergeben, nicht in Screenshots oder Fehlerberichten zeigen. Ist er doch einmal öffentlich geworden, lege in AI Studio einen neuen an und schalte den alten ab.

AshtaPrint enthält keinen API-Schlüssel. Du verwendest deinen eigenen, und dafür gelten die [Bedingungen von Google](https://ai.google.dev/gemini-api/terms). Ob du den kostenlosen oder den bezahlten Dienst nutzt, entscheidest du selbst.

## Weitere Kameras einrichten

Das geht mit jeder Netzwerkkamera, die unter einer Webadresse ein Einzelbild liefert (oft „Snapshot“ genannt). Die Adresse steht in der Anleitung oder auf der Webseite der Kamera.

1. Klicke im Tab „Kameras“ auf **Kameras …** und dann auf **Neue Kamera**.
2. Trage Name und Bildadresse ein, zum Beispiel `http://192.168.178.60/snapshot.jpg`. Benutzer und Passwort brauchst du nur, wenn die Kamera danach fragt.
3. Klicke auf **Testbild holen**. Mit **Zuschneiden** ziehst du den Bereich auf, der bleiben soll, mit **Ausblenden** machst du Stellen schwarz. Was fehlt oder schwarz ist, geht weder an die KI noch ins Tagebuch.
4. Klicke auf **Speichern**. Danach wählst du die Kamera neben „Kamerabild“ aus.

### Livebilder ansehen

Trag dafür unter **Kameras …** auch die Adresse des Livebilds ein, meist `rtsp://…`. Bei der OctoPrint-Kamera geht es meist ohne Eintrag.

Im Tab **Kameras** hakst du oben an, welche Livebilder du sehen willst. Ein Doppelklick macht eines groß, noch einer führt zurück. **Eigenes Fenster** löst ein Bild heraus, zum Beispiel für einen zweiten Bildschirm. Drehung, Zuschnitt und ausgeblendete Bereiche gelten auch hier. Die Bilder laufen nur, solange der Tab zu sehen ist.

Die Kamera muss H.264 oder JPG senden. Sendet sie H.265, zeigt **In VLC öffnen** unter **Kameras …** das unveränderte Bild im [VLC media player](https://www.videolan.org), falls er installiert ist.

### Kameras steuern mit AshtaCam

AshtaCam findet Netzwerkkameras und USB-Webcams selbst. Kameras mit yi-hack kannst du damit schalten und gemeinsam einrichten. Du findest es in AshtaPrint unter **Kameras > AshtaCam** und als eigenes Programm im Startmenü. Beide benutzen dieselbe Kameraliste.

**Bild zuschneiden:** Klicke auf das Bild der Kamera und dann auf **Zuschneiden**. Mit **Ausblenden** schwärzt du einzelne Stellen. Hast du dieselbe Kamera im Livebild schon zugeschnitten oder gedreht, übernimmt AshtaCam das einmal. Danach stellst du beide getrennt ein.

Hast du es beim Setup nicht mitinstalliert, klicke dort auf **AshtaCam installieren**. Mit jeder neuen Version von AshtaPrint erneuert das Setup auch AshtaCam, deine Kameraliste bleibt. AshtaCam gehört immer nur zu deinem Windows-Konto.

### Sicherheit

Bei einer http-Adresse gehen Bild und je nach Kamera auch das Passwort unverschlüsselt durch dein Heimnetz. Nimm dafür kein Passwort, das du woanders verwendest.

## Alles ausschalten

Der Knopf **Alles ausschalten …** im Tab „Drucken“ schaltet der Reihe nach die Heizungen aus, wartet, bis die Düse unter 50 °C ist, fährt den Raspberry Pi herunter und schaltet danach Steckdosen aus. Läuft ein Druck, passiert nichts. Im Zweifel bleibt der Strom an, zum Beispiel wenn der Pi noch antwortet.

**Rechte in OctoPrint:** Der Benutzer, mit dem AshtaPrint verbunden ist, braucht die Rechte „System“ (Pi herunterfahren) und „Steuerung“ (Heizungen aus). Administratoren haben beide.

**Steckdosen:** Es gehen Steckdosen und Steckdosenleisten von Shelly ab der zweiten Generation (Plus, Pro, Gen3, Gen4), ganz ohne Cloud. Ohne Steckdose fährt AshtaPrint nur den Pi herunter.

1. Gib der Shelly im Router eine feste Adresse.
2. Klicke auf **Alles ausschalten …**, trage die Adresse ein, zum Beispiel `192.168.178.70`, und klicke auf **Steckdosen abfragen**.
3. Hake die Dosen an, die ausgehen sollen. Wähle nie die Dose, an der dein PC, der Router oder ein WLAN-Verstärker hängt.
4. Klicke auf **Jetzt ausschalten …**. Läuft gerade ein Druck, hake stattdessen **Nach dem laufenden Druck automatisch ausschalten** an.

Der Haken gilt nur für den laufenden Druck. Der PC und AshtaPrint müssen bis zum Ende an bleiben, der PC schläft so lange nicht von selbst ein. Ist der Druck fertig, hast du noch 60 Sekunden, um es anzuhalten. Bricht der Druck ab oder meldet der Drucker einen Fehler, schaltet AshtaPrint nichts aus.

Zum Einschalten benutzt du die Taste an der Steckdose oder die Shelly-Webseite.

## Menü am Drucker

Mit einer angepassten Marlin-Firmware steht am Display des Druckers ein Menü „AshtaPrint“. AshtaPrint muss dafür auf dem PC laufen. Ob deine Firmware das Menü hat, erkennt AshtaPrint selbst. Ohne sie ändert sich nichts.

- **Alles ausschalten** macht dasselbe wie der Knopf im Tab „Drucken“, mit den dort gewählten Steckdosen. Die Rückfrage kommt am Drucker. Solange ein Druck läuft, lehnt AshtaPrint ab.
- **Druck gut** und **Druck schlecht** tragen das Ergebnis ins Tagebuch ein. Ein zweiter Tastendruck korrigiert den ersten.
- **Foto machen** legt ein Bild der zuletzt gewählten Kamera ins Tagebuch, auch während des Drucks. Gibt es schon ein Foto, entsteht ein zweiter Eintrag.

Während des Drucks zeigt das Display außerdem Fortschritt und Restzeit aus AshtaPrint, wenn Cura die Datei erzeugt hat. OctoPrint übernimmt diese Werte. Beendest du AshtaPrint mitten im Druck, bleiben sie dort und am Display stehen.

**Rechte in OctoPrint:** Der Benutzer, mit dem AshtaPrint verbunden ist, braucht „Terminal“ und „Steuerung“ (Control), zum Ausschalten auch „System“. Was fehlt, steht unter **Hilfe > Menü am Drucker …**.

## Aufbau und Bauen

- `Kern`: OctoPrint- und KI-Zugriff, G-Code-Auswertung, Regeln (ohne Oberfläche)
- `App`: Fenster (WinForms, WebView2)
- `App/go2rtc`: Seite und Einstellungen für das Livebild. Das Programm [go2rtc](https://github.com/AlexxIT/go2rtc) (MIT-Lizenz, © 2022 Alexey Khit) holt der erste Bau von GitHub und prüft es anhand der Prüfsumme.
- `Cura`: Erweiterung für Cura (Python). Der Bau packt sie zu `AshtaPrint.curapackage`. Sie steht wie Cura unter der [LGPL 3](Cura/files/plugins/AshtaPrint/LICENSE), alles andere unter der GPL 2.
- `AshtaCam`: das Programm zum Steuern von Kameras, ebenfalls mit `Kern`, `App` und `Tests`. Seine Oberfläche ist eine Webseite (`AshtaCam/Kern/Ui`). `AshtaCam/Probe` startet sie ohne Windows, zum Ausprobieren im Browser.
  `AshtaCam.exe --plugin` öffnet kein Fenster, schreibt eine Zeile JSON mit der Adresse der Oberfläche (`seite`) auf die Standardausgabe und endet, sobald die Standardeingabe geschlossen wird. So zeigt AshtaPrint es im Tab „Kameras“.
- `Directory.Build.props`: Version und go2rtc-Fassung für beide Programme
- `Tests`: `dotnet test Tests` und `dotnet test AshtaCam/Tests`

„Ashta“ ist Sanskrit für „acht“. Das Logo ist ein Kalmar: acht Arme für den Namen, und zwei Fangarme für die KI, die genau einen Vorschlag reicht.

Bauen: `dotnet publish App -c Release -o ausgabe` und `dotnet publish AshtaCam/App -c Release -o ausgabe/AshtaCam`

Programm und Setup nur lokal bauen: `.\publish-local.ps1`, ohne Signatur mit `-NoSign`

Beide Skripte holen zuerst selbst den neuesten Stand von GitHub und zeigen Version und Stand an. Klappt das Holen nicht, bauen sie nichts. Mit `-NoPull` nehmen sie den vorhandenen Stand.

Release: `.\publish-release.ps1` testet, baut das Setup und legt auf GitHub einen Entwurf an. Mit `-Public` ist das Release sofort öffentlich. Vorher die Version in `Directory.Build.props` erhöhen und in `CHANGELOG.md` eintragen.

## Haftung

Falls dein Benchy sinkt, dein Filament streikt oder die Welt untergeht: AshtaPrint war's nicht. Deshalb gibt es auch keine Gewährleistung.

*Im Ernst: AshtaPrint macht nur Vorschläge, die Entscheidung triffst du. Lass den Drucker nicht unbeaufsichtigt laufen. Im Übrigen gelten die Regelungen der [GPL 2](LICENSE).*

## Marken

AshtaPrint ist kompatibel mit OctoPrint. [OctoPrint ist eine eingetragene Marke.](https://octoprint.org)
UltiMaker und Cura sind Marken von UltiMaker.
Dieses Programm gehört weder zum OctoPrint-Projekt noch zu UltiMaker und wird von beiden nicht unterstützt.
