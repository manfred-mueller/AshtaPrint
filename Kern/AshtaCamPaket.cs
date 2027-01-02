using System.IO.Compression;

namespace AshtaPrint.Kern;

/// <summary>Findet das heruntergeladene AshtaCam, als ZIP oder entpackt, und legt es an seinen festen Platz.</summary>
public static class AshtaCamPaket
{
    public const string Programm = "AshtaCam.exe";
    private static readonly string Baustein = Path.Combine("go2rtc", "go2rtc.exe");

    /// <summary>Das neueste Paket in diesen Ordnern oder null. Tiefer als zwei Ebenen wird nicht gesucht.</summary>
    public static string? Suchen(IEnumerable<string> ordner)
    {
        var funde = new List<FileInfo>();
        foreach (var o in ordner.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                funde.AddRange(new DirectoryInfo(o).EnumerateFiles("AshtaCam*.zip"));
                foreach (var u in new DirectoryInfo(o).EnumerateDirectories("AshtaCam*"))
                    funde.AddRange(new[] { Path.Combine(u.FullName, Programm), Path.Combine(u.FullName, "AshtaCam", Programm) }.Where(Vollstaendig).Select(p => new FileInfo(p)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* dann eben ohne diesen Ordner */ }
        }
        return funde.OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
    }

    /// <summary>Ersetzt eine ältere Fassung am selben Platz erst, wenn die neue vollständig da und geprüft ist.</summary>
    /// <param name="quelle">ZIP-Datei oder AshtaCam.exe aus dem entpackten Ordner.</param>
    /// <param name="echt">Prüft das ausgepackte Programm, bevor es an seinen Platz kommt.</param>
    /// <returns>Der Pfad zum eingerichteten Programm.</returns>
    public static string Einrichten(string quelle, string ziel, Func<string, bool> echt)
    {
        var neu = ziel + ".neu";
        var alt = ziel + ".alt";
        Loeschen(neu);
        Loeschen(alt);
        try
        {
            if (Path.GetExtension(quelle).Equals(".zip", StringComparison.OrdinalIgnoreCase)) Auspacken(quelle, neu);
            else Kopieren(Path.GetDirectoryName(Path.GetFullPath(quelle))!, neu);
            if (!Vollstaendig(Path.Combine(neu, Programm)) || !echt(Path.Combine(neu, Programm)))
                throw new InvalidOperationException("Das ist kein vollständiges AshtaCam-Paket.");
            if (Directory.Exists(ziel)) Verschieben(ziel, alt);
            try { Verschieben(neu, ziel); }
            catch when (Directory.Exists(alt) && !Directory.Exists(ziel)) { Directory.Move(alt, ziel); throw; }
        }
        finally
        {
            Loeschen(neu);
            Loeschen(alt);
        }
        return Path.Combine(ziel, Programm);
    }

    private static bool Vollstaendig(string programm) => File.Exists(programm) && File.Exists(Path.Combine(Path.GetDirectoryName(programm)!, Baustein));

    private static void Auspacken(string zip, string ziel)
    {
        using var z = ZipFile.OpenRead(zip);
        var exe = z.Entries.FirstOrDefault(e => e.Name.Equals(Programm, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("In dieser ZIP-Datei steckt kein AshtaCam.");
        var davor = exe.FullName[..^exe.Name.Length];
        foreach (var e in z.Entries.Where(e => e.Name.Length > 0 && e.FullName.StartsWith(davor, StringComparison.Ordinal)))
        {
            var datei = Path.GetFullPath(Path.Combine(ziel, e.FullName[davor.Length..]));
            // Ein präpariertes Paket darf nirgendwo anders hinschreiben.
            if (!datei.StartsWith(Path.GetFullPath(ziel) + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(datei)!);
            e.ExtractToFile(datei);
        }
    }

    // Nur was zu AshtaCam gehört: Die Datei kann lose zwischen anderen Downloads liegen.
    private static void Kopieren(string von, string ziel)
    {
        Directory.CreateDirectory(Path.Combine(ziel, "go2rtc"));
        foreach (var d in new[] { Programm, "LICENSE.txt", Baustein, Path.Combine("go2rtc", "LICENSE.txt") })
            if (File.Exists(Path.Combine(von, d))) File.Copy(Path.Combine(von, d), Path.Combine(ziel, d));
    }

    /// <summary>Ein eben beendetes Programm und der Virenscanner halten Dateien noch kurz fest.</summary>
    private static void Verschieben(string von, string nach)
    {
        for (int i = 1; ; i++)
        {
            try { Directory.Move(von, nach); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i == 20) throw new InvalidOperationException("AshtaCam ließ sich nicht an seinen Platz legen. Läuft es noch in einem eigenen Fenster? Dann schließ es und versuch es noch einmal.", ex);
                Thread.Sleep(250);
            }
        }
    }

    private static void Loeschen(string ordner)
    {
        try { if (Directory.Exists(ordner)) Directory.Delete(ordner, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* räumt der nächste Versuch weg */ }
    }
}
