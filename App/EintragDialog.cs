using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Neuer Tagebucheintrag: Druck wählen, die Einstellungen kommen aus der Datei.</summary>
internal sealed class EintragDialog : Form
{
    private readonly ListBox _wahl = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _stand = new() { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 6, 3, 6) };
    private readonly Button _ok = new() { Text = "Eintragen", AutoSize = true };
    private readonly DruckKontext _k;
    private readonly CancellationToken _ende;

    private sealed record Zeile(string Text, PiDatei? Pi = null, bool Assistent = false) { public override string ToString() => Text; }

    public Eintrag? Ergebnis { get; private set; }

    public EintragDialog(DruckKontext k, CancellationToken ende)
    {
        (_k, _ende) = (k, ende);
        Text = "Neuer Eintrag";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(620, 420);
        MinimumSize = new Size(440, 320);
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(12);

        var ab = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        var unten = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        unten.Controls.Add(ab);
        unten.Controls.Add(_ok);
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { AutoSize = true, Text = $"Welcher Druck? Eingetragen wird er mit {k.Drucker.Name.Replace("&", "&&")} und {k.Filament.Name}, wie im Tab „Assistent“ gewählt." }, 0, 0);
        t.Controls.Add(_wahl, 0, 1);
        t.Controls.Add(_stand, 0, 2);
        t.Controls.Add(unten, 0, 3);
        Controls.Add(t);
        CancelButton = ab;
        AcceptButton = _ok;

        if (k.Datei is not null) _wahl.Items.Add(new Zeile("Aus dem Tab „Assistent“: " + k.Dateiname, Assistent: true));
        _wahl.Items.Add(new Zeile("Ohne Datei, nur Notiz und Foto"));
        _wahl.SelectedIndex = 0;
        _wahl.DoubleClick += async (_, _) => await EintragenAsync();
        _ok.Click += async (_, _) => await EintragenAsync();
        Load += async (_, _) => await LadenAsync();
    }

    private async Task LadenAsync()
    {
        if (_k.Pi is not { } pi) { _stand.Text = "Nicht mit OctoPrint verbunden, deshalb fehlt die Liste vom Pi."; return; }
        _stand.Text = "Lade die Liste vom Pi …";
        try
        {
            var dateien = await pi.DateienAsync(_ende);
            if (IsDisposed) return;
            foreach (var d in dateien.Take(100))
                _wahl.Items.Add(new Zeile($"{d.Name}  ({(d.Gedruckt is { } g ? $"{(d.Erfolg ? "gedruckt" : "abgebrochen")} {g.LocalDateTime:dd.MM.yyyy HH:mm}" : "kein Druck verzeichnet")})", d));
            _stand.Text = "";
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) _stand.Text = "Liste vom Pi nicht lesbar: " + Klartext.Fuer(ex); }
    }

    private async Task EintragenAsync()
    {
        if (!_ok.Enabled || _wahl.SelectedItem is not Zeile z) return;
        GcodeInfo? info = z.Assistent ? _k.Datei : null;
        if (z.Pi is { } d && _k.Pi is { } pi)
        {
            _ok.Enabled = _wahl.Enabled = false;
            _stand.Text = "Lese die Einstellungen vom Pi …";
            try { info = await Task.Run(() => pi.DateiLesenAsync("local", d.Pfad, _ende)); }
            catch (OperationCanceledException) when (_ende.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                _ok.Enabled = _wahl.Enabled = true;
                _stand.Text = "Einstellungen nicht lesbar: " + Klartext.Fuer(ex);
                return;
            }
            if (IsDisposed || !Visible) return;   // inzwischen abgebrochen
        }
        Ergebnis = Eintrag.Neu(z.Pi?.Gedruckt?.LocalDateTime ?? DateTime.Now, z.Pi?.Name ?? (z.Assistent ? _k.Dateiname : ""), _k.Drucker.Name, _k.Filament.Name, info);
        DialogResult = DialogResult.OK;
    }
}
