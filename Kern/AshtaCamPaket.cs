using System.IO.Compression;

namespace AshtaPrint.Kern;

/// <summary>Legt AshtaCam an seinen festen Platz, aus dem Setup von AshtaPrint oder aus einem eigenen Paket (ZIP oder entpackt).</summary>
public static class AshtaCamPaket
{
    public const string Programm = "AshtaCam.exe";
    private static readonly string Baustein = Path.Combine("go2rtc", "go2rtc.exe");

    /// <summary>Das AshtaCam, das dem Setup von AshtaPrint beilag, oder null. go2rtc teilen sich beide, deshalb liegt es nur einmal da.</summary>
    /// <param name="ordner">Ordner von AshtaPrint.exe.</param>
    public static string? Mitgeliefert(string ordner)
    {
        var p = Path.Combine(ordner, "AshtaCam", Programm);
        return File.Exists(p) && BausteinVon(p) is not null ? p : null;
    }

    /// <summary>Ist etwas zu tun? Eine gleiche oder neuere Fassung bleibt, wie sie ist. Ohne lesbare Versionen auch.</summary>
    public static bool Lohnt(Version? vorhanden, Version? neu) => neu is not null && vorhanden is not null && neu > vorhanden;

    private static string? BausteinVon(string programm)
    {
        var o = Path.GetDirectoryName(Path.GetFullPath(programm))!;
        return new[] { o, Path.GetDirectoryName(o) ?? o }.Select(x => Path.Combine(x, "go2rtc")).FirstOrDefault(x => File.Exists(Path.Combine(x, "go2rtc.exe")));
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
            else Kopieren(quelle, neu);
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
    private static void Kopieren(string programm, string ziel)
    {
        var von = Path.GetDirectoryName(Path.GetFullPath(programm))!;
        var baustein = BausteinVon(programm) ?? throw new InvalidOperationException("Das ist kein vollständiges AshtaCam-Paket.");
        Directory.CreateDirectory(Path.Combine(ziel, "go2rtc"));
        foreach (var (q, z) in new[] { (Path.Combine(von, Programm), Programm), (Path.Combine(von, "LICENSE.txt"), "LICENSE.txt"),
            (Path.Combine(baustein, "go2rtc.exe"), Baustein), (Path.Combine(baustein, "LICENSE.txt"), Path.Combine("go2rtc", "LICENSE.txt")) })
            if (File.Exists(q)) File.Copy(q, Path.Combine(ziel, z));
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
