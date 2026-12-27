# AshtaPrint

Windows-Programm, das OctoPrint anzeigt und G-Code vor dem Druck mit festen Regeln prüft.
Es liest nur mit und kann am Drucker nichts auslösen. Eine KI ist noch nicht eingebaut.

- `Kern`: OctoPrint-Zugriff, G-Code-Auswertung, Regeln (ohne Oberfläche)
- `App`: Fenster (WinForms, WebView2)
- `Tests`: `dotnet test Tests`

„Ashta“ ist Sanskrit für „acht“.

Bauen: `dotnet publish App -c Release -o ausgabe`

Kompatibel mit OctoPrint. OctoPrint ist eine eingetragene Marke. Dieses Programm gehört nicht zum OctoPrint-Projekt.
