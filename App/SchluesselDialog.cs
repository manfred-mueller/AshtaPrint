using System.Diagnostics;

namespace AshtaPrint;

/// <summary>Eingabe des KI-Schlüssels. Ein gespeicherter Schlüssel wird nie wieder angezeigt.</summary>
internal sealed class SchluesselDialog : Form
{
    private readonly TextBox _feld = new() { UseSystemPasswordChar = true, Width = 400 };
    public string Schluessel => _feld.Text.Trim();

    public SchluesselDialog()
    {
        Text = "Gemini-Schlüssel";
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var link = new LinkLabel { Text = "Schlüssel in Google AI Studio anlegen", AutoSize = true };
        link.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo("https://aistudio.google.com/apikey") { UseShellExecute = true });
        var ok = new Button { Text = "Speichern", AutoSize = true, DialogResult = DialogResult.OK, Enabled = false };
        var abbrechen = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        _feld.TextChanged += (_, _) => ok.Enabled = Schluessel.Length > 0;
        var knoepfe = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
        knoepfe.Controls.AddRange([ok, abbrechen]);

        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Location = new Point(12, 12) };
        t.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(400, 0), Text = "Füge deinen Schlüssel ein. Windows speichert ihn verschlüsselt für dein Benutzerkonto." });
        t.Controls.Add(link);
        t.Controls.Add(_feld);
        t.Controls.Add(knoepfe);
        Controls.Add(t);
        AcceptButton = ok;
        CancelButton = abbrechen;
        ActiveControl = _feld;
    }
}
