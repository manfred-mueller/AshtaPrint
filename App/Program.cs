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
        // Sonst zeigt Windows Forms bei einem unerwarteten Fehler sein eigenes Fenster, und das ist englisch.
        Application.ThreadException += (_, a) => MessageBox.Show(
            $"In {Titel} ist etwas schiefgegangen.\n\n{Kern.Klartext.Fuer(a.Exception)}\n\nDu kannst weiterarbeiten. Geht danach etwas nicht mehr, starte {Titel} neu. Ein laufender Druck geht davon unabhängig weiter.",
            Titel, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.SetColorMode(SystemColorMode.System);   // hell/dunkel wie Windows
        Application.Run(new Hauptfenster(datei));
    }
}
