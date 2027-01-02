using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Übersetzt eine Fehlermeldung mit festen Texten. Fragt OctoPrint nur nach der letzten Meldung und ändert nichts.</summary>
internal sealed class FehlerDialog : Form
{
    private readonly ComboBox _meldung = new() { Dock = DockStyle.Fill, MaxLength = 2000 };
    private readonly Label _herkunft = new() { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 6, 3, 10) };
    private readonly TextBox _text = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };

    public FehlerDialog(OctoPrintClient? pi, string? ausStatus, CancellationToken ct)
    {
        Text = "Fehler erklären";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(680, 470);
        MinimumSize = new Size(480, 360);
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(12);

        var ok = new Button { Text = "Schließen", AutoSize = true, DialogResult = DialogResult.OK, Anchor = AnchorStyles.Right };
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // sonst wächst die Spalte mit langen Texten
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { AutoSize = true, Text = "Meldung vom Drucker-Display oder aus OctoPrint, eintippen oder auswählen:" }, 0, 0);
        t.Controls.Add(_meldung, 0, 1);
        t.Controls.Add(_herkunft, 0, 2);
        t.Controls.Add(_text, 0, 3);
        t.Controls.Add(ok, 0, 4);
        Controls.Add(t);
        CancelButton = ok;

        foreach (var f in Fehlerhilfe.Bekannte) _meldung.Items.Add(f.Beispiel);
        _meldung.TextChanged += (_, _) => Zeige();
        Zeige();
        Load += async (_, _) => await HoleAsync(pi, ausStatus, ct);
    }

    private void Zeige() => _text.Text = Fehlerhilfe.Text(_meldung.Text).ReplaceLineEndings();

    private async Task HoleAsync(OctoPrintClient? pi, string? ausStatus, CancellationToken ct)
    {
        if (pi is null) { _herkunft.Text = "AshtaPrint ist nicht mit OctoPrint verbunden. Die Erklärungen gehen trotzdem."; return; }
        _herkunft.Text = "Frage OctoPrint nach der letzten Meldung …";
        DruckerFehler? f = null;
        string? problem = null;
        try { f = await pi.LetzterFehlerAsync(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
        catch (Exception ex) { problem = Klartext.Fuer(ex); }
        if (IsDisposed) return;

        if (f is null && !string.IsNullOrEmpty(ausStatus)) f = new DruckerFehler(ausStatus, null);
        if (f is null)
        {
            _herkunft.Text = problem is null ? "OctoPrint kennt gerade keine Fehlermeldung." : "Die letzte Meldung ließ sich nicht abrufen: " + problem;
            return;
        }
        _herkunft.Text = "Das ist die letzte Meldung aus OctoPrint. Sie kann schon behoben sein." + f.Folge switch
        {
            "emergency" => " OctoPrint hat den Drucker per Not-Aus gestoppt.",
            "disconnect" => " OctoPrint hat die Verbindung getrennt.",
            "cancel" => " OctoPrint hat den Druck abgebrochen.",
            _ => "",
        };
        // Was inzwischen eingetippt wurde, bleibt stehen.
        if (_meldung.Text.Length == 0) _meldung.Text = f.Text;
    }
}
