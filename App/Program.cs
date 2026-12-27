namespace AshtaPrint;

internal static class Program
{
    /// <summary>Anzeigename. Wird das Programm umbenannt, genügt für die Oberfläche diese Zeile.</summary>
    public const string Titel = "AshtaPrint";

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);   // hell/dunkel wie Windows
        Application.Run(new Hauptfenster());
    }
}
