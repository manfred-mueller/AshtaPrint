using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Reiter „Livebild“ im Tab „Kameras“: ausgewählte Livebilder nebeneinander. Sie laufen nur, solange er zu sehen ist.</summary>
internal sealed class KamerasSeite : TabPage
{
    private readonly FlowLayoutPanel _leiste = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
    private readonly Raster _raster = new() { Dock = DockStyle.Fill };
    private readonly Func<Einstellungen> _einstellungen;
    private readonly Func<OctoPrintClient?> _pi;
    private readonly Action _speichern;
    private readonly CancellationToken _ende;
    private Form? _fenster;

    public KamerasSeite(Func<Einstellungen> einstellungen, Func<OctoPrintClient?> pi, Action speichern, CancellationToken ende) : base("Livebild")
    {
        (_einstellungen, _pi, _speichern, _ende) = (einstellungen, pi, speichern, ende);
        Controls.Add(_raster);
        Controls.Add(_leiste);
    }

    private bool Sichtbar => Visible && _fenster is not { WindowState: FormWindowState.Minimized } && !_ende.IsCancellationRequested;

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (_fenster is null && FindForm() is { } f)
        {
            _fenster = f;
            f.SizeChanged += (_, _) => { if (Sichtbar != _raster.Laeuft) Aktualisieren(); };   // auch beim Minimieren anhalten
        }
        Aktualisieren();
    }

    private void Aktualisieren()
    {
        if (IsDisposed || Disposing) return;
        if (!Sichtbar) { _raster.Anhalten(); return; }
        Leiste();
        _raster.Zeige(_einstellungen().GezeigteKameras(), _pi, _ende);
    }

    private void Leiste()
    {
        var e = _einstellungen();
        var gezeigt = e.GezeigteKameras().Select(k => k.Id).ToHashSet();
        _leiste.SuspendLayout();
        foreach (var c in _leiste.Controls.Cast<Control>().ToList()) c.Dispose();
        foreach (var k in e.KamerasFuerTab)
        {
            var h = new CheckBox
            {
                Text = (k.HatLivebild ? k.Name : k.Name + " (kein Livebild eingetragen)").Replace("&", "&&"),
                Checked = gezeigt.Contains(k.Id), Enabled = k.HatLivebild, AutoSize = true, Anchor = AnchorStyles.Left,
            };
            h.CheckedChanged += (_, _) =>
            {
                if (h.Checked) gezeigt.Add(k.Id); else gezeigt.Remove(k.Id);
                e.KamerasImTab = [.. gezeigt];
                _speichern();
                _raster.Zeige(e.GezeigteKameras(), _pi, _ende);
            };
            _leiste.Controls.Add(h);
        }
        var verwalten = new Button { Text = "Kameras …", AutoSize = true, Anchor = AnchorStyles.Left };
        // Erst nach dem Klick, weil die Leiste samt Knopf danach neu entsteht.
        verwalten.Click += (_, _) => BeginInvoke(() => { if (KamerasDialog.Verwalten(this, e, 0, _pi(), _speichern, _ende)) Aktualisieren(); });
        _leiste.Controls.Add(verwalten);
        _leiste.ResumeLayout();
    }

    /// <summary>Ordnet die Bilder so an, dass sie möglichst groß sind. Eines lässt sich allein zeigen.</summary>
    private sealed class Raster : Panel
    {
        private readonly List<Kachel> _kacheln = [];
        private readonly Label _leer = new()
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Visible = false,
            Text = "Hake oben an, welche Kameras du hier sehen willst.\nNeue Kameras trägst du unter „Kameras …“ ein, mit der Adresse des Livebilds.",
        };
        private string? _gross;   // bleibt beim Wechseln des Tabs erhalten

        public bool Laeuft { get; private set; }

        public Raster() => Controls.Add(_leer);

        public void Anhalten()
        {
            Laeuft = false;
            foreach (var k in _kacheln) k.Dispose();
            _kacheln.Clear();
        }

        public void Zeige(IReadOnlyList<KameraEinstellung> kameras, Func<OctoPrintClient?> pi, CancellationToken ende)
        {
            Laeuft = true;
            // Was sich nicht geändert hat, läuft ohne Unterbrechung weiter.
            foreach (var weg in _kacheln.Where(a => !kameras.Contains(a.Kamera)).ToList()) { _kacheln.Remove(weg); weg.Dispose(); }
            var neu = kameras.Select(k => _kacheln.Find(a => a.Kamera == k) ?? Anlegen(k, pi, ende)).ToList();
            _kacheln.Clear();
            _kacheln.AddRange(neu);
            _leer.Visible = neu.Count == 0;
            Anordnen();
        }

        private Kachel Anlegen(KameraEinstellung k, Func<OctoPrintClient?> pi, CancellationToken ende)
        {
            var a = new Kachel(k, pi, ende);
            a.GrossOderZurueck += () => { _gross = _gross == k.Id ? null : k.Id; Anordnen(); };
            Controls.Add(a);
            return a;
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Anordnen(); }

        private void Anordnen()
        {
            if (_kacheln.Count == 0 || Width < 10 || Height < 10) return;
            var eine = _kacheln.Count == 1 ? _kacheln[0] : _kacheln.Find(k => k.Kamera.Id == _gross);
            int n = eine is null ? _kacheln.Count : 1, spalten = Spalten(n, Width, Height), zeilen = (n + spalten - 1) / spalten;
            int i = 0;
            foreach (var k in _kacheln)
            {
                bool da = eine is null || k == eine;
                if (da)
                {
                    int s = i % spalten, z = i / spalten;
                    k.Bounds = Rectangle.FromLTRB(Width * s / spalten, Height * z / zeilen, Width * (s + 1) / spalten, Height * (z + 1) / zeilen);
                    i++;
                }
                k.Stand(gross: k == eine, allein: _kacheln.Count == 1);
                k.Visible = da;
            }
        }

        /// <summary>Zwei stehen nebeneinander, solange das Fenster nicht hochkant ist. Sonst so, dass ein Bild im Format 16:9 am größten wird.</summary>
        private static int Spalten(int n, int breite, int hoehe) => n == 2 && breite >= hoehe ? 2 : Enumerable.Range(1, n)
            .OrderByDescending(s => Math.Min(breite / (double)s, hoehe / (double)((n + s - 1) / s) * 16 / 9)).ThenByDescending(s => s).First();
    }

    /// <summary>Ein Livebild mit Namen und Knöpfen.</summary>
    private sealed class Kachel : Panel
    {
        private readonly Button _groesse = new() { AutoSize = true, Anchor = AnchorStyles.Right };
        public KameraEinstellung Kamera { get; }
        public event Action? GrossOderZurueck;

        public Kachel(KameraEinstellung k, Func<OctoPrintClient?> pi, CancellationToken ende)
        {
            Kamera = k;
            Padding = new Padding(3);
            var bild = new LivebildAnsicht(k, pi, ende) { Dock = DockStyle.Fill };
            bild.Doppelklick += () => GrossOderZurueck?.Invoke();
            var name = new Label { Text = k.Name, UseMnemonic = false, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            var fenster = new Button { Text = "Eigenes Fenster", AutoSize = true, Anchor = AnchorStyles.Right };
            fenster.Click += (_, _) => LivebildFenster.Oeffnen(k, pi, ende);
            _groesse.Click += (_, _) => GrossOderZurueck?.Invoke();
            var kopf = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 1 };
            kopf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            kopf.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            kopf.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            kopf.Controls.Add(name, 0, 0);
            kopf.Controls.Add(_groesse, 1, 0);
            kopf.Controls.Add(fenster, 2, 0);
            Controls.Add(bild);
            Controls.Add(kopf);
        }

        public void Stand(bool gross, bool allein)
        {
            _groesse.Text = gross ? "Zurück" : "Groß";
            _groesse.Visible = !allein;
        }
    }
}
