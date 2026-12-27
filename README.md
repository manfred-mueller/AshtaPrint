<p align="center"><img src="Bilder/logo.svg" width="260" alt="AshtaPrint: Kalmar mit acht Armen, zwei Fangarme halten einen Funken"></p>

# AshtaPrint

Windows-Programm, kompatibel mit OctoPrint: Es zeigt den Drucker an und prüft G-Code vor dem Druck mit festen Regeln.
Zur Auswahl stehen zwölf gängige Drucker und die Materialien PLA, PETG, TPU und ABS. Andere Drucker trägst du unter „Eigener Drucker …“ ein.
Meldet der Drucker einen Fehler, sagt „Fehler erklären …“ auf Deutsch, was er bedeutet und was du prüfen kannst. Das geht ohne KI.
Der Assistent und die KI lesen nur mit und lösen am Drucker nichts aus. Im Tab „OctoPrint“ siehst du die normale OctoPrint-Oberfläche. Dort bedienst du den Drucker wie gewohnt selbst, auch mit „Drucken“ und „Abbruch“. Microsoft Defender SmartScreen ist in diesem Tab ausgeschaltet, Links nach außen öffnen sich in deinem normalen Browser.

Im Tab „KI“ beurteilt Google Gemini auf Wunsch das Foto eines Testdrucks und schlägt genau eine Änderung vor.
Dafür brauchst du einen [eigenen Schlüssel aus Google AI Studio](#eigenen-gemini-schlüssel-einrichten). Wählst du den passenden Druck aus der Liste vom Pi, kennt die KI auch deine Einstellungen. Gesendet wird erst auf Klick und nur, was die Vorschau zeigt.
Fotos kannst du hineinziehen, auch direkt von einem per USB angeschlossenen Handy. Sie werden vorher verkleinert und von Metadaten wie dem Aufnahmeort befreit.

**[Neueste Version herunterladen](https://github.com/manfred-mueller/AshtaPrint/releases/latest)** (64-Bit-Windows) · [Webseite](https://manfred-mueller.org/AshtaPrint/)

## Eigenen Gemini-Schlüssel einrichten

Den Schlüssel brauchst du nur für den Tab „KI“. Alles andere geht ohne.

1. Öffne [Google AI Studio, Seite „API Keys“](https://aistudio.google.com/apikey) und melde dich mit deinem Google-Konto an. Google verlangt ein Mindestalter von 18 Jahren.
2. Bestätige die Nutzungsbedingungen. Neue Nutzer bekommen dabei automatisch ein Projekt und einen Schlüssel. Sonst klicke auf **Create API key**.
3. Kopiere den Schlüssel.
4. Klicke in AshtaPrint im Tab „KI“ auf **Schlüssel …**, füge ihn ein und klicke auf **Speichern**.

Windows speichert den Schlüssel verschlüsselt für dein Benutzerkonto. Behandle ihn wie ein Passwort: nicht weitergeben, nicht in Screenshots oder Fehlerberichten zeigen. Ist er doch einmal öffentlich geworden, lege in AI Studio einen neuen an und schalte den alten ab.

AshtaPrint enthält keinen API-Schlüssel. Du verwendest deinen eigenen, und dafür gelten die [Bedingungen von Google](https://ai.google.dev/gemini-api/terms). Ob du den kostenlosen oder den bezahlten Dienst nutzt, entscheidest du selbst.

## Aufbau und Bauen

- `Kern`: OctoPrint- und KI-Zugriff, G-Code-Auswertung, Regeln (ohne Oberfläche)
- `App`: Fenster (WinForms, WebView2)
- `Tests`: `dotnet test Tests`

„Ashta“ ist Sanskrit für „acht“. Das Logo ist ein Kalmar: acht Arme für den Namen, und zwei Fangarme für die KI, die genau einen Vorschlag reicht.

Bauen: `dotnet publish App -c Release -o ausgabe`

Programm und Setup nur lokal bauen: `.\publish-local.ps1`, ohne Signatur mit `-NoSign`

Release: `.\publish-release.ps1` testet, baut das Setup und legt auf GitHub einen Entwurf an. Mit `-Public` ist das Release sofort öffentlich. Vorher die Version in `App/App.csproj` erhöhen und in `CHANGELOG.md` eintragen.

## Haftung

Falls dein Benchy sinkt, dein Filament streikt oder die Welt untergeht: AshtaPrint war's nicht. Deshalb gibt es auch keine Gewährleistung.

*Im Ernst: AshtaPrint macht nur Vorschläge, die Entscheidung triffst du. Lass den Drucker nicht unbeaufsichtigt laufen. Im Übrigen gelten die Regelungen der [GPL 2](LICENSE).*

## Marken

AshtaPrint ist kompatibel mit OctoPrint. [OctoPrint ist eine eingetragene Marke.](https://octoprint.org)
Dieses Programm gehört nicht zum OctoPrint-Projekt und wird nicht von ihm unterstützt.
