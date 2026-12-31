namespace AshtaPrint;

internal static class Program
{
    /// <summary>Anzeigename. Wird das Programm umbenannt, genügt für die Oberfläche diese Zeile.</summary>
    public const string Titel = "AshtaPrint";

    [STAThread]
    private static void Main(string[] args)
    {
        var datei = Einzelstart.Datei(args);
        using var platz = Einzelstart.Belegen();
        // Antwortet das laufende Fenster nicht, startet AshtaPrint eben noch einmal.
        if (platz is null && Einzelstart.Weitergeben(datei)) return;

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);   // hell/dunkel wie Windows
        Application.Run(new Hauptfenster(datei));
    }
}
