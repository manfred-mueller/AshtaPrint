using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Steckdosen einrichten und „Alles ausschalten“ starten, sofort oder nach dem laufenden Druck.</summary>
internal sealed class AusschaltenDialog : Form
{
    private readonly TextBox _adresse = new() { Dock = DockStyle.Fill, MaxLength = 200, PlaceholderText = "leer lassen, wenn nur der Pi herunterfahren soll" };
    private readonly TextBox _passwort = new() { Dock = DockStyle.Fill, MaxLength = 200, UseSystemPasswordChar = true, PlaceholderText = "nur, wenn in der Shelly eines eingestellt ist" };
    private readonly Button _abfragen = new() { Text = "Steckdosen abfragen", AutoSize = true };
    private readonly CheckedListBox _dosen = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly Label _stand = new() { AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(3, 6, 3, 6) };
    private readonly CheckBox _nachDruck = new() { AutoSize = true, Text = "Nach dem laufenden Druck automatisch ausschalten" };
    private readonly Button _jetzt = new() { Text = "Jetzt ausschalten …", AutoSize = true };
    private readonly CancellationTokenSource _zu = new();
    private readonly Func<SteckdosenEinstellung, CancellationToken, Task> _pruefen;
    private SteckdosenEinstellung _e;
    private string _kennung;
    private bool _setzt;

    public SteckdosenEinstellung Ergebnis => _e;
    public bool NachDruck => _nachDruck.Checked;
    public bool Jetzt { get; private set; }

    /// <param name="pruefen">Prüft Rechte und Erreichbarkeit, ohne etwas zu schalten. Wirft bei Problemen.</param>
    public AusschaltenDialog(SteckdosenEinstellung e, bool druckLaeuft, bool nachDruck, Func<SteckdosenEinstellung, CancellationToken, Task> pruefen)
    {
        (_e, _kennung, _pruefen) = (e, e.Kennung, pruefen);
        Text = "Alles ausschalten";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(600, 520);
        MinimumSize = new Size(560, 480);
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(12);

        static Label Absatz(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(3, 0, 3, 8) };
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int z = 0;
        void Zeile(Control c, Control? rechts = null, bool fuellt = false)
        {
            t.RowStyles.Add(fuellt ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            t.Controls.Add(c, 0, z);
            if (rechts is null) t.SetColumnSpan(c, 2); else t.Controls.Add(rechts, 1, z);
            z++;
        }
        static Label Name(string s) => new() { Text = s, AutoSize = true, Anchor = AnchorStyles.Left };
        Zeile(Absatz($"Der Reihe nach: Heizungen aus, warten bis die Düse unter {Ausschalter.KuehlGenug:0} °C ist, Raspberry Pi herunterfahren, Steckdosen aus. Läuft ein Druck, passiert nichts."));
        Zeile(Name("Adresse der Shelly:"), _adresse);
        Zeile(Name("Passwort:"), _passwort);
        Zeile(_abfragen);
        Zeile(_dosen, fuellt: true);
        Zeile(Absatz("Hake nur Dosen an, die am Ende stromlos sein sollen. Wähle nie die Dose, an der dieser PC, der Router oder ein WLAN-Verstärker hängt."));
        Zeile(_stand);
        Zeile(_nachDruck);

        var schliessen = new Button { Text = "Schließen", AutoSize = true, DialogResult = DialogResult.OK };
        var unten = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0) };
        unten.Controls.AddRange([schliessen, _jetzt]);
        Zeile(unten);
        Controls.Add(t);
        CancelButton = schliessen;

        _adresse.Text = e.Adresse;
        _passwort.Text = Einstellungen.ShellyOeffnen(e.PasswortGeschuetzt) ?? "";
        for (int i = 0; i < e.Nummern.Count; i++) _dosen.Items.Add(new Dose(e.Nummern[i], e.Namen.ElementAtOrDefault(i) ?? $"Steckdose {e.Nummern[i] + 1}"), true);
        _nachDruck.Enabled = druckLaeuft;
        _nachDruck.Checked = druckLaeuft && nachDruck;
        if (!druckLaeuft) _nachDruck.Text += " (gerade läuft keiner)";
        _jetzt.Enabled = !druckLaeuft;

        // Eine andere Adresse heißt ein anderes Gerät: Die alte Auswahl gilt dort nicht.
        _adresse.TextChanged += (_, _) => { _dosen.Items.Clear(); _kennung = ""; _stand.Text = ""; };
        _abfragen.Click += async (_, _) => await AbfragenAsync();
        _nachDruck.CheckedChanged += async (_, _) => { if (!_setzt && _nachDruck.Checked && !await GehtAsync()) { _setzt = true; _nachDruck.Checked = false; _setzt = false; } };
        _jetzt.Click += async (_, _) => await JetztAsync();
        FormClosing += (_, a) =>
        {
            if (DialogResult == DialogResult.None) DialogResult = DialogResult.OK;
            if (Uebernehmen()) _zu.Cancel(); else a.Cancel = true;
        };
    }

    private sealed record Dose(int Nummer, string Name) { public override string ToString() => Name; }

    private async Task AbfragenAsync()
    {
        _abfragen.Enabled = false;
        _stand.Text = "Frage die Shelly …";
        try
        {
            using var s = new Shelly(_adresse.Text, _passwort.Text);
            var kennung = await s.KennungAsync(_zu.Token);
            var da = await s.SteckdosenAsync(_zu.Token);
            if (IsDisposed) return;
            var gewaehlt = kennung == _kennung ? _dosen.CheckedItems.Cast<Dose>().Select(d => d.Nummer).ToHashSet() : [];
            _kennung = kennung;
            _dosen.Items.Clear();
            foreach (var d in da) _dosen.Items.Add(new Dose(d.Nummer, d.ToString()), gewaehlt.Contains(d.Nummer));
            _stand.Text = "Gefunden. Namen vergibst du auf der Webseite der Shelly.";
        }
        catch (OperationCanceledException) when (_zu.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) _stand.Text = Klartext.Fuer(ex); }
        finally { if (!IsDisposed) _abfragen.Enabled = true; }
    }

    private bool Uebernehmen()
    {
        var adresse = _adresse.Text.Trim();
        if (adresse.Length == 0) { _e = new(); return true; }
        try { Shelly.Adresse(adresse); }
        catch (ArgumentException ex) { _stand.Text = Klartext.Fuer(ex); return false; }
        var wahl = _dosen.CheckedItems.Cast<Dose>().ToList();
        // Ein gerade nicht lesbares Passwort nicht durch ein leeres ersetzen.
        var geschuetzt = _passwort.Text == (Einstellungen.ShellyOeffnen(_e.PasswortGeschuetzt) ?? "") ? _e.PasswortGeschuetzt : Einstellungen.ShellySchuetzen(_passwort.Text);
        _e = new() { Adresse = adresse, PasswortGeschuetzt = geschuetzt, Kennung = _kennung, Nummern = [.. wahl.Select(d => d.Nummer)], Namen = [.. wahl.Select(d => d.Name.Replace(" (an)", "").Replace(" (aus)", ""))] };
        return true;
    }

    /// <summary>Lieber jetzt eine Meldung als nachts nach dem Druck.</summary>
    private async Task<bool> GehtAsync()
    {
        if (!Uebernehmen()) return false;
        if (_e.Adresse.Length > 0 && _e.Nummern.Count == 0) { _stand.Text = "Frag die Steckdosen ab und hake an, welche ausgehen sollen. Oder lass die Adresse leer, dann fährt nur der Pi herunter."; return false; }
        Enabled = false;
        _stand.Text = "Prüfe Pi und Steckdosen …";
        try
        {
            await _pruefen(_e, _zu.Token);
            _stand.Text = "Geprüft: Pi und Steckdosen sind bereit.";
            return true;
        }
        catch (Exception ex) { if (!IsDisposed) _stand.Text = Klartext.Fuer(ex); return false; }
        finally { if (!IsDisposed) Enabled = true; }
    }

    private async Task JetztAsync()
    {
        if (!await GehtAsync() || IsDisposed) return;
        var was = _e.Schaltet ? "Danach gehen diese Steckdosen aus:\n" + string.Join("\n", _e.Namen.Select(n => "• " + n)) : "Steckdosen sind nicht eingerichtet, der Strom bleibt an.";
        if (MessageBox.Show(this, $"Heizungen und Raspberry Pi jetzt ausschalten?\n\n{was}", Program.Titel, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        Jetzt = true;
        DialogResult = DialogResult.OK;
    }

    protected override void Dispose(bool disposing) { if (disposing) _zu.Cancel(); base.Dispose(disposing); }
}
