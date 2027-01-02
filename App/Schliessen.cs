using System.ComponentModel;
using System.Diagnostics;

namespace AshtaPrint;

/// <summary>Findet und beendet AshtaPrint, AshtaCam und go2rtc in einem Ordner. Die Deinstallation ruft das auf, weil sich offene Programme nicht löschen lassen.</summary>
internal static class Schliessen
{
    public static bool Offen(string ordner)
    {
        var l = Laufende(ordner);
        l.ForEach(p => p.Dispose());
        return l.Count > 0;
    }

    /// <summary>False, wenn noch etwas läuft, zum Beispiel weil die Rückfrage von AshtaPrint mit „Nein“ beantwortet wurde.</summary>
    public static bool Alle(string ordner)
    {
        var fenster = Laufende(ordner).Where(p => p.MainWindowHandle != 0).ToList();
        // Mit einem offenen Dialog nimmt ein Fenster das Schließen nicht an, dann lohnt auch kein Warten.
        if (fenster.Count(p => !p.CloseMainWindow() && !p.HasExited && p.Responding) > 0) return false;
        // Solange ein Programm antwortet, entscheidet der Mensch davor. Nur ein hängendes wird hart beendet.
        foreach (var p in fenster) if (!Weg(p, 15_000) && !p.Responding) Beenden(p);
        if (fenster.Any(p => !p.HasExited)) return false;
        // Der Rest hat kein Fenster und endet sonst von selbst mit seinem Programm.
        foreach (var p in Laufende(ordner)) if (!Weg(p, 3_000)) Beenden(p);
        return !Offen(ordner);
    }

    private static List<Process> Laufende(string ordner)
    {
        var davor = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ordner)) + Path.DirectorySeparatorChar;
        return [.. new[] { "AshtaPrint", "AshtaCam", "go2rtc" }.SelectMany(Process.GetProcessesByName)
            .Where(p => p.Id != Environment.ProcessId && Pfad(p)?.StartsWith(davor, StringComparison.OrdinalIgnoreCase) == true)];
    }

    private static string? Pfad(Process p)
    {
        try { return p.MainModule?.FileName; }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { return null; }   // fremdes Konto oder gerade beendet
    }

    private static bool Weg(Process p, int ms)
    {
        try { return p.WaitForExit(ms); } catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { return true; }
    }

    private static void Beenden(Process p)
    {
        try { p.Kill(); p.WaitForExit(5_000); } catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
    }
}
