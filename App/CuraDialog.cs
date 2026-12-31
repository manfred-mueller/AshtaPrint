using System.Diagnostics;

namespace AshtaPrint;

/// <summary>Erklärt, wie die mitgelieferte Erweiterung in Cura kommt, und zeigt die Datei dazu im Explorer.</summary>
internal sealed class CuraDialog : Form
{
    private static readonly string Paket = Path.Combine(AppContext.BaseDirectory, "Cura", "AshtaPrint.curapackage");

    public CuraDialog()
    {
        Text = "Mit Cura verbinden";
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        static Label Absatz(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(3, 3, 3, 10) };
        var zeigen = new Button { Text = "Datei zeigen", AutoSize = true };
        var zu = new Button { Text = "Schließen", AutoSize = true, DialogResult = DialogResult.OK };
        var unten = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        unten.Controls.AddRange([zu, zeigen]);
        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        t.Controls.Add(Absatz("Danach gibt es in Cura den Knopf „Mit AshtaPrint prüfen“. Er übergibt die fertige Druckdatei, und AshtaPrint prüft sie sofort. Das richtest du nur einmal ein:"));
        t.Controls.Add(Absatz("1. Öffne Cura.\n2. Klicke hier auf „Datei zeigen“.\n3. Ziehe die Datei „AshtaPrint.curapackage“ in das Cura-Fenster.\n4. Beende Cura und starte es neu."));
        t.Controls.Add(Absatz("Nach dem Slicen klickst du in Cura auf den kleinen Pfeil neben dem blauen Knopf und wählst „Mit AshtaPrint prüfen“."));
        t.Controls.Add(unten);
        Controls.Add(t);
        AcceptButton = CancelButton = zu;
        zeigen.Click += (_, _) =>
        {
            if (!File.Exists(Paket)) { MessageBox.Show(this, "Die Datei fehlt. Installiere AshtaPrint bitte neu.\n" + Paket, Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{Paket}\"") { UseShellExecute = false });
        };
    }
}
