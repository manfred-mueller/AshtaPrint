<p align="center"><img src="Bilder/logo.svg" width="260" alt="AshtaPrint: Kalmar mit acht Armen, zwei Fangarme halten einen Funken"></p>

# AshtaPrint

Windows-Programm, kompatibel mit OctoPrint: Es zeigt den Drucker an und prüft G-Code vor dem Druck mit festen Regeln.
Der Assistent und die KI lesen nur mit und lösen am Drucker nichts aus. Im Tab „OctoPrint“ siehst du die normale OctoPrint-Oberfläche. Dort bedienst du den Drucker wie gewohnt selbst, auch mit „Drucken“ und „Abbruch“.

Im Tab „KI“ beurteilt Google Gemini auf Wunsch das Foto eines Testdrucks und schlägt genau eine Änderung vor.
Dafür brauchst du einen [eigenen Schlüssel aus Google AI Studio](#eigenen-gemini-schlüssel-einrichten). Wählst du den passenden Druck aus der Liste vom Pi, kennt die KI auch deine Einstellungen. Gesendet wird erst auf Klick und nur, was die Vorschau zeigt.
Fotos kannst du hineinziehen, auch direkt von einem per USB angeschlossenen Handy. Sie werden vorher verkleinert und von Metadaten wie dem Aufnahmeort befreit.

## Eigenen Gemini-Schlüssel einrichten

Den Schlüssel brauchst du nur für den Tab „KI“. Alles andere geht ohne.

1. Öffne [Google AI Studio, Seite „API Keys“](https://aistudio.google.com/apikey) und melde dich mit deinem Google-Konto an. Google verlangt ein Mindestalter von 18 Jahren.
2. Bestätige die Nutzungsbedingungen. Neue Nutzer bekommen dabei automatisch ein Projekt und einen Schlüssel. Sonst klicke auf **Create API key**.
3. Aktiviere für das Projekt die Abrechnung, wenn du im Europäischen Wirtschaftsraum bist (siehe unten).
4. Kopiere den Schlüssel.
5. Klicke in AshtaPrint im Tab „KI“ auf **Schlüssel …**, füge ihn ein und klicke auf **Speichern**.

Windows speichert den Schlüssel verschlüsselt für dein Benutzerkonto. Behandle ihn wie ein Passwort: nicht weitergeben, nicht in Screenshots oder Fehlerberichten zeigen. Ist er doch einmal öffentlich geworden, lege in AI Studio einen neuen an und schalte den alten ab.

**Europäischer Wirtschaftsraum:** Laut den [Gemini-Bedingungen](https://ai.google.dev/gemini-api/terms) dürfen Programme, die die Gemini-API nutzen, Menschen im EWR nur mit den bezahlten Diensten angeboten werden. Als bezahlt gilt der Zugriff über ein Projekt mit aktivem Abrechnungskonto. Verwende dort deshalb einen Schlüssel mit aktivierter Abrechnung. Laut [Google](https://ai.google.dev/gemini-api/docs/billing) sind dafür mindestens 5 US-Dollar Guthaben im Voraus nötig. Die Kosten rechnet Google direkt mit dir ab, und du kannst dort ein monatliches Limit setzen.

Stand der Angaben: Dezember 2026. Das ist ein Hinweis und keine Rechtsberatung, es gelten die Bedingungen von Google.

## Aufbau und Bauen

- `Kern`: OctoPrint- und KI-Zugriff, G-Code-Auswertung, Regeln (ohne Oberfläche)
- `App`: Fenster (WinForms, WebView2)
- `Tests`: `dotnet test Tests`

„Ashta“ ist Sanskrit für „acht“. Das Logo ist ein Kalmar: acht Arme für den Namen, und zwei Fangarme für die KI, die genau einen Vorschlag reicht.

Bauen: `dotnet publish App -c Release -o ausgabe`

Release: `.\publish-release.ps1` testet, baut das Setup und legt auf GitHub einen Entwurf an. Mit `-DryRun` wird nur gebaut, mit `-Public` ist das Release sofort öffentlich. Vorher die Version in `App/App.csproj` erhöhen und in `CHANGELOG.md` eintragen.

AshtaPrint is compatible with OctoPrint. [OctoPrint is a registered trademark.](https://octoprint.org)
Dieses Programm gehört nicht zum OctoPrint-Projekt und wird nicht von ihm unterstützt.
