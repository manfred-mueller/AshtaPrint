<p align="center"><img src="Bilder/logo.svg" width="260" alt="AshtaPrint: Kalmar mit acht Armen, zwei Fangarme halten einen Funken"></p>

# AshtaPrint

Windows-Programm, kompatibel mit OctoPrint: Es zeigt den Drucker an und prüft G-Code vor dem Druck mit festen Regeln.
Es liest nur mit und kann am Drucker nichts auslösen.

Im Tab „KI“ beurteilt Google Gemini auf Wunsch das Foto eines Testdrucks und schlägt genau eine Änderung vor.
Dafür brauchst du einen eigenen Schlüssel aus Google AI Studio. Wählst du den passenden Druck aus der Liste vom Pi, kennt die KI auch deine Einstellungen. Gesendet wird erst auf Klick und nur, was die Vorschau zeigt.
Fotos kannst du hineinziehen, auch direkt von einem per USB angeschlossenen Handy. Sie werden vorher verkleinert und von Metadaten wie dem Aufnahmeort befreit.

- `Kern`: OctoPrint- und KI-Zugriff, G-Code-Auswertung, Regeln (ohne Oberfläche)
- `App`: Fenster (WinForms, WebView2)
- `Tests`: `dotnet test Tests`

„Ashta“ ist Sanskrit für „acht“. Das Logo ist ein Kalmar: acht Arme für den Namen, und zwei Fangarme für die KI, die genau einen Vorschlag reicht.

Bauen: `dotnet publish App -c Release -o ausgabe`

Release: `.\publish-release.ps1` testet, baut das Setup und legt auf GitHub einen Entwurf an. Mit `-DryRun` wird nur gebaut, mit `-Public` ist das Release sofort öffentlich. Vorher die Version in `App/App.csproj` erhöhen und in `CHANGELOG.md` eintragen.

AshtaPrint is compatible with OctoPrint. [OctoPrint is a registered trademark.](https://octoprint.org)
Dieses Programm gehört nicht zum OctoPrint-Projekt und wird nicht von ihm unterstützt.
