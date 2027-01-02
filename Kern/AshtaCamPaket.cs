namespace AshtaPrint.Kern;

/// <summary>Legt AshtaCam an seinen festen Platz, ins Konto des Benutzers.</summary>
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
    /// <param name="quelle">Das mitgelieferte AshtaCam.exe.</param>
    /// <param name="echt">Prüft das kopierte Programm, bevor es an seinen Platz kommt.</param>
    /// <returns>Der Pfad zum eingerichteten Programm.</returns>
    public static string Einrichten(string quelle, string ziel, Func<string, bool> echt)
    {
        var neu = ziel + ".neu";
        var alt = ziel + ".alt";
        Loeschen(neu);
        Loeschen(alt);
        try
        {
            Kopieren(quelle, neu);
            if (!Vollstaendig(Path.Combine(neu, Programm)) || !echt(Path.Combine(neu, Programm)))
                throw new InvalidOperationException("Das mitgelieferte AshtaCam ist unvollständig. Vielleicht hat der Virenscanner etwas entfernt. Installiere AshtaPrint neu.");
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

    private static void Kopieren(string programm, string ziel)
    {
        var von = Path.GetDirectoryName(Path.GetFullPath(programm))!;
        var baustein = BausteinVon(programm) ?? throw new InvalidOperationException("Das mitgelieferte AshtaCam ist unvollständig. Vielleicht hat der Virenscanner etwas entfernt. Installiere AshtaPrint neu.");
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
