// Startet nur Kern und Oberfläche, ohne Windows-Fenster, zum Ausprobieren im Browser:
//   dotnet run --project AshtaCam/Probe -- <Ordner für die Kameraliste> <Pfad zu go2rtc>
// Passwörter liegen dabei lesbar in der Datei.
using AshtaCam.Kern;

await using var z = new Zentrale(new Ablage(Path.Combine(args[0], "kameras.json")), new Offen(), args[1]) { Takt = TimeSpan.FromSeconds(4), AshtaPrint = new(Path.Combine(args[0], "einstellungen.json")) };
await using var s = await Server.StartenAsync(z, Path.Combine(args[0], "Bilder"));
Console.WriteLine(s.Seite);
await Console.In.ReadLineAsync();

internal sealed class Offen : ISchutz
{
    public string Schuetzen(string klartext) => klartext;
    public string? Oeffnen(string geschuetzt) => geschuetzt;
}
