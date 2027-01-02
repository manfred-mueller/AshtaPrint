namespace AshtaPrint;

internal static class Program
{
    /// <summary>Anzeigename. Wird das Programm umbenannt, genügt für die Oberfläche diese Zeile.</summary>
    public const string Titel = "AshtaPrint";

    private const string AshtaCamInstallieren = "--ashtacam-installieren";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is [AshtaCamInstallieren, ..]) { AshtaCamAusSetup(still: args.Contains("--still")); return; }
        // Für die Deinstallation: Code 0 heißt zu, 1 heißt noch offen.
        if (args is ["--offen", var o]) { Environment.ExitCode = Schliessen.Offen(o) ? 1 : 0; return; }
        if (args is ["--schliessen", var z]) { Environment.ExitCode = Schliessen.Alle(z) ? 0 : 1; return; }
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

    /// <summary>
    /// Ruft das Setup auf, wenn der Haken für AshtaCam gesetzt ist. Es läuft im Konto des Benutzers, weil AshtaCam dorthin gehört.
    /// AshtaPrint selbst ist dann schon installiert, ein Fehler hier bricht deshalb nichts ab.
    /// </summary>
    private static void AshtaCamAusSetup(bool still)
    {
        try { AshtaCamSeite.AusSetup(); }
        catch (Exception ex)
        {
            Environment.ExitCode = 1;
            if (!still) MessageBox.Show("AshtaCam ließ sich nicht installieren.\n\n" + Kern.Klartext.Fuer(ex) +
                "\n\nAshtaPrint ist davon nicht betroffen. Nachholen kannst du es dort im Tab „Kameras“, Reiter „AshtaCam“.", Titel, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
