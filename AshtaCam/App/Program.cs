using System.Diagnostics;
using System.Text.Json;
using AshtaCam.Kern;
using Microsoft.Win32;

namespace AshtaCam;

internal static class Program
{
    public const string Titel = "AshtaCam";
    /// <summary>Kameraliste und Webansicht. Das Fenster und der Tab in AshtaPrint benutzen dieselbe Liste.</summary>
    public static readonly string Ordner = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Titel);

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--plugin"]) { PluginAsync().GetAwaiter().GetResult(); return; }

        ApplicationConfiguration.Initialize();
        // Ein zweiter Start holt nur das offene Fenster nach vorn.
        using var zeigen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AshtaCam.Zeigen", out bool erster);
        if (!erster) { zeigen.Set(); return; }
        PfadMerken();
        Application.Run(new Hauptfenster(zeigen));
    }

    /// <summary>
    /// So startet AshtaPrint das Programm für seinen Tab: kein Fenster, in der Standardausgabe steht eine Zeile JSON mit der
    /// Adresse der Oberfläche („seite“) oder dem Grund, warum es nicht geht („fehler“). Schluss ist, sobald AshtaPrint die Eingabe schließt.
    /// </summary>
    private static async Task PluginAsync()
    {
        try
        {
            await using var z = NeueZentrale();
            await using var s = await Server.StartenAsync(z, Bilder);
            Melden(new { seite = s.Seite.AbsoluteUri });
            while (await Console.In.ReadLineAsync() is not null) { }
        }
        catch (Exception ex) { Melden(new { fehler = ex.Message }); }

        static void Melden(object was) { Console.Out.WriteLine(JsonSerializer.Serialize(was)); Console.Out.Flush(); }
    }

    public static string Bilder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Titel);

    public static Zentrale NeueZentrale() =>
        new(new Ablage(Path.Combine(Ordner, "kameras.json")), new Schutz(), Path.Combine(AppContext.BaseDirectory, "go2rtc", "go2rtc.exe"), Gruppe.Aufnehmen)
        { AshtaPrint = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AshtaPrint", "einstellungen.json")) };

    /// <summary>Daran erkennt AshtaPrint, dass AshtaCam da ist und wo.</summary>
    private static void PfadMerken()
    {
        try { using var k = Registry.CurrentUser.CreateSubKey(@"Software\AshtaCam"); k.SetValue("Pfad", Environment.ProcessPath!); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { Trace.TraceWarning(ex.Message); }
    }
}
