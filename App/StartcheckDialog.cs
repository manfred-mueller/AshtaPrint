using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Liste zum Abhaken vor langen Drucken. Startet nichts, das machst du in OctoPrint.</summary>
internal sealed class StartcheckDialog : Form
{
    private readonly Label _datei = Zeile();
    private readonly Label _fertig = Zeile();
    private readonly NumericUpDown _rolle = new() { Maximum = 10000, Width = 80, TextAlign = HorizontalAlignment.Right };
    private readonly NumericUpDown _spule = new() { Maximum = 3000, Width = 80, TextAlign = HorizontalAlignment.Right };
    private readonly Label _bedarf = Zeile();
    private readonly Label _stand = Zeile();
    private readonly List<CheckBox> _punkte = [];
    private readonly System.Windows.Forms.Timer _uhr = new() { Interval = 10_000 };
    private readonly DruckKontext _k;

    public int SpuleGramm => (int)_spule.Value;

    /// <param name="inOctoPrint">Datei, die in OctoPrint gerade ausgewählt ist.</param>
    public StartcheckDialog(DruckKontext k, int spuleGramm, string? inOctoPrint, Tagebuch tagebuch)
    {
        _k = k;
        Text = "Startcheck";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(720, 640);
        MinimumSize = new Size(560, 480);
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(12);
        _spule.Value = Math.Clamp(spuleGramm, 0, 3000);

        var t = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Add(Control c) { t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.Controls.Add(c, 0, t.RowStyles.Count - 1); }
        static FlowLayoutPanel Reihe(params Control[] c)
        {
            var z = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            foreach (var x in c) { x.Anchor = AnchorStyles.Left; z.Controls.Add(x); }
            return z;
        }
        static Label Wort(string s) => new() { Text = s, AutoSize = true };
        Label Titel(string s) => new() { Text = s, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 12, 3, 4) };

        Add(_datei);
        Add(_fertig);
        Add(Titel("Reicht das Filament?"));
        Add(Reihe(Wort("Rolle mit Spule wiegt"), _rolle, Wort("g, leere Spule"), _spule, Wort("g (meist 150 bis 250 g)")));
        Add(_bedarf);
        Add(Titel("Vor dem Start abhaken"));
        foreach (var p in Startcheck.Punkte)
        {
            var c = new CheckBox { Text = p.Text, AutoSize = true, Margin = new Padding(3, 4, 3, 0) };
            c.CheckedChanged += (_, _) => Zeige();
            _punkte.Add(c);
            Add(c);
            Add(new Label { Text = p.Hilfe, AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(22, 0, 3, 2) });
        }
        Add(_stand);

        var eintragen = new Button { Text = "Ins Tagebuch eintragen", AutoSize = true, Enabled = k.Datei is not null };
        var zu = new Button { Text = "Schließen", AutoSize = true, DialogResult = DialogResult.OK };
        var unten = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        unten.Controls.Add(zu);
        unten.Controls.Add(eintragen);
        var rollbar = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        rollbar.Controls.Add(t);
        Controls.Add(rollbar);
        Controls.Add(unten);
        CancelButton = zu;

        eintragen.Click += (_, _) =>
        {
            try
            {
                tagebuch.Speichern(Eintrag.Neu(DateTime.Now, k.Dateiname, k.Drucker.Name, k.Filament.Name, k.Datei));
                eintragen.Enabled = false;
                eintragen.Text = "Eingetragen";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { MessageBox.Show(this, "Der Eintrag ließ sich nicht speichern.\n\n" + Klartext.Fuer(ex), Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        _rolle.ValueChanged += (_, _) => Zeige();
        _spule.ValueChanged += (_, _) => Zeige();
        // Auch beim Tippen rechnen, nicht erst beim Verlassen des Feldes.
        _rolle.KeyUp += (_, _) => _ = _rolle.Value;
        _spule.KeyUp += (_, _) => _ = _spule.Value;
        _uhr.Tick += (_, _) => Zeige();
        _uhr.Start();

        if (k.Datei is { } g)
        {
            _datei.Text = $"Datei: {k.Dateiname.Replace("&", "&&")}, Filament: {k.Filament.Name}";
            int warnungen = Regeln.Pruefen(g, k.Filament, k.Drucker).Count(b => b.Stufe == Stufe.Warnung);
            if (warnungen > 0) { _datei.Text += $"\nDie Prüfung im Tab „Assistent“ zeigt {(warnungen == 1 ? "eine Warnung" : warnungen + " Warnungen")}. Sieh dort zuerst nach."; _datei.ForeColor = Color.OrangeRed; }
            if (inOctoPrint is not null && inOctoPrint != k.Dateiname)
                _datei.Text += $"\nIn OctoPrint ist gerade eine andere Datei ausgewählt: {inOctoPrint.Replace("&", "&&")}";
        }
        else _datei.Text = "Noch keine Datei geprüft. Prüfe im Tab „Assistent“ zuerst deine Druckdatei, dann rechnet der Startcheck Filament und Fertigzeit aus.";
        Zeige();
    }

    private static Label Zeile() => new() { AutoSize = true, Margin = new Padding(3, 4, 3, 4) };

    private void Zeige()
    {
        _fertig.Text = _k.Datei is null ? "" : Startcheck.Fertig(DateTime.Now, _k.Datei.Druckzeit);
        var b = Startcheck.Rolle(_k.Datei?.FilamentMeter, _k.Filament.Name, _rolle.Value > 0 ? (double)_rolle.Value : null, (double)_spule.Value);
        _bedarf.Text = _k.Datei is null ? "Ohne geprüfte Datei ist der Bedarf nicht bekannt." : b.Titel + "\n" + b.Erklaerung;
        _bedarf.ForeColor = b.Stufe switch { Stufe.Ok => Color.SeaGreen, Stufe.Warnung => Color.OrangeRed, _ => ForeColor };
        int offen = _punkte.Count(p => !p.Checked);
        _stand.Text = offen switch
        {
            0 => "Alles abgehakt. Den Druck startest du selbst in OctoPrint.",
            1 => "Noch ein Punkt offen.",
            _ => $"Noch {offen} Punkte offen.",
        };
        _stand.ForeColor = offen == 0 ? Color.SeaGreen : ForeColor;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _uhr.Dispose();
        base.Dispose(disposing);
    }
}
