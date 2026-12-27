# AshtaPrint

Windows-Programm, das OctoPrint anzeigt und G-Code vor dem Druck mit festen Regeln prüft.
Es liest nur mit und kann am Drucker nichts auslösen.

Im Tab „KI“ beurteilt Google Gemini auf Wunsch das Foto eines Testdrucks und schlägt genau eine Änderung vor.
Dafür brauchst du einen eigenen Schlüssel aus Google AI Studio. Wählst du den passenden Druck aus der Liste vom Pi, kennt die KI auch deine Einstellungen. Gesendet wird erst auf Klick und nur, was die Vorschau zeigt.
Fotos kannst du hineinziehen, auch direkt von einem per USB angeschlossenen Handy. Sie werden vorher verkleinert und von Metadaten wie dem Aufnahmeort befreit.

- `Kern`: OctoPrint- und KI-Zugriff, G-Code-Auswertung, Regeln (ohne Oberfläche)
- `App`: Fenster (WinForms, WebView2)
- `Tests`: `dotnet test Tests`

„Ashta“ ist Sanskrit für „acht“.

Bauen: `dotnet publish App -c Release -o ausgabe`

Kompatibel mit OctoPrint. OctoPrint ist eine eingetragene Marke. Dieses Programm gehört nicht zum OctoPrint-Projekt.
