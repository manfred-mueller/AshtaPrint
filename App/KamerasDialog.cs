using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Kameras eintragen und je Kamera festlegen, was vom Bild übrig bleibt.</summary>
internal sealed class KamerasDialog : Form
{
    private readonly ListBox _wahl = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Button _neu = new() { Text = "Neue Kamera", AutoSize = true };
    private readonly Button _weg = new() { Text = "Entfernen", AutoSize = true };
    private readonly TextBox _name = Feld(60), _adresse = Feld(1000), _live = Feld(1000), _benutzer = Feld(100), _passwort = Feld(200);
    private readonly Button _vlc = new() { Text = "In VLC öffnen", AutoSize = true, Enabled = false, Anchor = AnchorStyles.Right, Margin = new Padding(3, 0, 0, 0) };
    private readonly Button _test = new() { Text = "Testbild holen", AutoSize = true };
    private readonly Button _drehen = new() { Text = "Drehen", AutoSize = true };
    private readonly RadioButton _schneiden = new() { Text = "Zuschneiden", AutoSize = true, Checked = true };
    private readonly RadioButton _verdecken = new() { Text = "Ausblenden", AutoSize = true };
    private readonly Button _ganz = new() { Text = "Ganzes Bild", AutoSize = true };
    private readonly Button _zurueck = new() { Text = "Letzte Ausblendung weg", AutoSize = true };
    private readonly Label _stand = new() { AutoSize = true, Margin = new Padding(3, 4, 3, 4) };
    private readonly BereichBild _bild = new() { Dock = DockStyle.Fill };

    private readonly OctoPrintClient? _pi;
    private readonly CancellationToken _ende;
    private readonly List<KameraEinstellung> _liste;
    /// <summary>Passwörter im Klartext, solange das Fenster offen ist. Null: gespeichert, aber nicht lesbar.</summary>
    private readonly Dictionary<string, string?> _passwoerter;
    private readonly Dictionary<string, Bitmap> _bilder = [];
    private int _i = -1;
    private bool _zeigt, _holt;

    /// <summary>Zuerst die OctoPrint-Kamera, dann die weiteren.</summary>
    public IReadOnlyList<KameraEinstellung> Ergebnis => _liste;
    public string Gewaehlt => _liste[_i].Id;

    /// <summary>Zeigt das Fenster und übernimmt das Ergebnis. False bei „Abbrechen“.</summary>
    public static bool Verwalten(IWin32Window fenster, Einstellungen e, int gewaehlt, OctoPrintClient? pi, Action speichern, CancellationToken ende)
    {
        using var d = new KamerasDialog([e.OctoPrintKamera, .. e.WeitereKameras], gewaehlt, pi, ende);
        if (d.ShowDialog(fenster) != DialogResult.OK) return false;
        e.OctoPrintKamera = d.Ergebnis[0];
        e.WeitereKameras = [.. d.Ergebnis.Skip(1)];
        e.LetzteKamera = d.Gewaehlt;
        speichern();
        return true;
    }

    public KamerasDialog(IEnumerable<KameraEinstellung> kameras, int gewaehlt, OctoPrintClient? pi, CancellationToken ende)
    {
        (_liste, _pi, _ende) = ([.. kameras], pi, ende);
        _passwoerter = _liste.ToDictionary(k => k.Id, k => Einstellungen.PasswortOeffnen(k.PasswortGeschuetzt));
        _passwort.UseSystemPasswordChar = true;
        Text = "Kameras";
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(940, 680);
        MinimumSize = new Size(760, 560);
        MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(12);
        Controls.Add(Bauen());

        foreach (var k in _liste) _wahl.Items.Add(k.Name);
        _wahl.SelectedIndexChanged += (_, _) => { if (!_zeigt && _wahl.SelectedIndex >= 0) Waehle(_wahl.SelectedIndex); };
        _neu.Click += (_, _) => Neu();
        _weg.Click += (_, _) => Entfernen();
        _name.TextChanged += (_, _) => { if (!_zeigt) { Uebernehmen(); _zeigt = true; _wahl.Items[_i] = _name.Text; _zeigt = false; } };
        _live.TextChanged += (_, _) => _vlc.Enabled = _live.Text.Trim().Length > 0;
        _vlc.Click += (_, _) => { Uebernehmen(); Vlc.Oeffnen(this, _liste[_i]); };
        _test.Click += async (_, _) => await TestbildAsync();
        _drehen.Click += (_, _) =>
        {
            Uebernehmen();
            _liste[_i] = _liste[_i].Weitergedreht();
            if (_bilder.TryGetValue(_liste[_i].Id, out var b)) b.RotateFlip(RotateFlipType.Rotate90FlipNone);
            ZeigeBild();
        };
        _ganz.Click += (_, _) => { _liste[_i] = _liste[_i] with { Zuschnitt = null }; ZeigeBild(); };
        _zurueck.Click += (_, _) => { _liste[_i] = _liste[_i] with { Verdeckt = [.. _liste[_i].Verdeckt.SkipLast(1)] }; ZeigeBild(); };
        _bild.Gezogen += b =>
        {
            _liste[_i] = _schneiden.Checked ? _liste[_i] with { Zuschnitt = b } : _liste[_i] with { Verdeckt = [.. _liste[_i].Verdeckt, b] };
            ZeigeBild();
        };
        _wahl.SelectedIndex = Math.Clamp(gewaehlt, 0, _liste.Count - 1);
    }

    private Control Bauen()
    {
        static FlowLayoutPanel Reihe(params Control[] c)
        {
            var z = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            foreach (var x in c) { x.Anchor = AnchorStyles.Left; z.Controls.Add(x); }
            return z;
        }
        var felder = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
        felder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        felder.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Zeile(string text, Control f)
        {
            felder.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left });
            felder.Controls.Add(f);
        }
        _adresse.PlaceholderText = "http://192.168.178.60/snapshot.jpg";
        _live.PlaceholderText = "freiwillig, zum Beispiel rtsp://192.168.178.60/live";
        _benutzer.PlaceholderText = "nur, wenn die Kamera danach fragt";
        Zeile("Name:", _name);
        Zeile("Bildadresse:", _adresse);
        // Falls das eingebaute Livebild nicht geht, zum Beispiel bei H.265, und zum Eingrenzen von Fehlern.
        var live = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        live.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        live.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        live.Controls.Add(_live, 0, 0);
        live.Controls.Add(_vlc, 1, 0);
        Zeile("Livebild:", live);
        Zeile("Benutzer:", _benutzer);
        Zeile("Passwort:", _passwort);

        var links = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 8, 0) };
        links.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        links.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        links.Controls.Add(_wahl, 0, 0);
        links.Controls.Add(Reihe(_neu, _weg), 0, 1);

        var ok = new Button { Text = "Speichern", AutoSize = true };
        var ab = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => Speichern();
        CancelButton = ab;
        var unten = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0) };
        unten.Controls.AddRange([ab, ok]);

        var rechts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = new Padding(0) };
        rechts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var c in new Control[] { felder, Reihe(_test, _drehen, _schneiden, _verdecken, _ganz, _zurueck), _stand, _bild, unten })
        {
            rechts.RowStyles.Add(c == _bild ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            rechts.Controls.Add(c);
        }
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.Controls.Add(links, 0, 0);
        t.Controls.Add(rechts, 1, 0);
        return t;
    }

    private static TextBox Feld(int laenge) => new() { Dock = DockStyle.Fill, MaxLength = laenge };

    private void Waehle(int i)
    {
        Uebernehmen();
        _i = i;
        var k = _liste[i];
        _zeigt = true;
        _wahl.SelectedIndex = i;
        _name.Text = k.Name;
        _adresse.Text = k.IstOctoPrint ? "kommt aus OctoPrint" : k.Adresse;
        _live.Text = k.Livebild;
        _benutzer.Text = k.Benutzer;
        _passwort.Text = _passwoerter[k.Id] ?? "";
        _name.Enabled = _adresse.Enabled = _benutzer.Enabled = _passwort.Enabled = _weg.Enabled = !k.IstOctoPrint;
        _zeigt = false;
        ZeigeBild();
        if (_passwoerter[k.Id] is null) _stand.Text = "Das gespeicherte Passwort lässt sich nicht lesen. Trag es bitte neu ein.";
    }

    /// <summary>Felder in die Liste schreiben.</summary>
    private void Uebernehmen()
    {
        if (_i < 0) return;
        var k = _liste[_i];
        _liste[_i] = k.IstOctoPrint ? k with { Livebild = _live.Text.Trim() }
            : k with { Name = _name.Text.Trim(), Adresse = _adresse.Text.Trim(), Livebild = _live.Text.Trim(), Benutzer = _benutzer.Text.Trim() };
        if (_passwoerter[k.Id] is not null || _passwort.Text.Length > 0) _passwoerter[k.Id] = _passwort.Text;
    }

    private void Neu()
    {
        Uebernehmen();
        var k = new KameraEinstellung { Name = $"Kamera {_liste.Count + 1}" };
        _liste.Add(k);
        _passwoerter[k.Id] = "";
        _zeigt = true;
        _wahl.Items.Add(k.Name);
        _zeigt = false;
        Waehle(_liste.Count - 1);
        _adresse.Focus();
    }

    private void Entfernen()
    {
        var k = _liste[_i];
        if (k.IstOctoPrint) return;
        if (_bilder.Remove(k.Id, out var b)) { _bild.Zeige(null, k); b.Dispose(); }
        _passwoerter.Remove(k.Id);
        int i = _i;
        _i = -1;
        _liste.RemoveAt(i);
        _zeigt = true;
        _wahl.Items.RemoveAt(i);
        _zeigt = false;
        Waehle(i - 1);
    }

    private void ZeigeBild()
    {
        var k = _liste[_i];
        bool da = _bilder.TryGetValue(k.Id, out var b);
        _bild.Zeige(b, k);
        _drehen.Enabled = _schneiden.Enabled = _verdecken.Enabled = da;
        _ganz.Enabled = k.Zuschnitt is not null;
        _zurueck.Enabled = k.Verdeckt.Count > 0;
        _test.Enabled = !_holt;
        if (!_holt) _stand.Text = da ? "Zieh mit der Maus ein Rechteck auf. Abgeschnittenes und Schwarzes geht weder an die KI noch ins Tagebuch." : "";
    }

    private async Task TestbildAsync()
    {
        if (_holt) return;
        Uebernehmen();
        if (!AdressenOrdnen(_i)) return;
        var k = _liste[_i];
        _holt = true;
        _test.Enabled = false;
        _stand.Text = "Hole das Bild von der Kamera …";
        try
        {
            var neu = await Foto.KameraRohAsync(k, _passwoerter[k.Id] ?? "", _pi, _ende);
            int i = _liste.FindIndex(x => x.Id == k.Id);
            if (IsDisposed || i < 0) { neu.Dispose(); return; }
            // Wurde währenddessen gedreht, muss das neue Bild mit.
            neu.RotateFlip((RotateFlipType)((_liste[i].Drehung - k.Drehung) & 3));
            _bilder.Remove(k.Id, out var alt);
            _bilder[k.Id] = neu;
            _holt = false;
            ZeigeBild();
            alt?.Dispose();
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _holt = false;
            ZeigeBild();
            Melden($"Von „{k.Name}“ kam kein Bild.\n\n{Klartext.Fuer(ex)}");
        }
        finally { _holt = false; }
    }

    /// <summary>Prüft die Adressen einer Kamera und zieht Zugangsdaten aus der Bildadresse in die eigenen Felder.</summary>
    private bool AdressenOrdnen(int i)
    {
        var k = _liste[i];
        try
        {
            if (k.Name.Length == 0) throw new ArgumentException("Gib der Kamera bitte einen Namen.");
            if (k.Livebild.Length > 0) Kameraabruf.LivebildLesen(k.Livebild);
            if (k.IstOctoPrint) return true;
            if (k.Adresse.Length == 0) throw new ArgumentException("Trag bitte die Bildadresse der Kamera ein. Sie steht in ihrer Anleitung oder auf ihrer Webseite.");
            var (adresse, benutzer, passwort) = Kameraabruf.Lesen(k.Adresse);
            _liste[i] = k with { Adresse = adresse.AbsoluteUri, Benutzer = benutzer ?? k.Benutzer };
            if (passwort is not null) _passwoerter[k.Id] = passwort;
            if (i == _i)
            {
                _zeigt = true;
                (_adresse.Text, _benutzer.Text, _passwort.Text) = (_liste[i].Adresse, _liste[i].Benutzer, _passwoerter[k.Id] ?? "");
                _zeigt = false;
            }
            return true;
        }
        catch (ArgumentException ex)
        {
            if (i != _i) Waehle(i);
            Melden(Klartext.Fuer(ex));
            return false;
        }
    }

    private void Speichern()
    {
        Uebernehmen();
        for (int i = 0; i < _liste.Count; i++) if (!AdressenOrdnen(i)) return;
        for (int i = 0; i < _liste.Count; i++)
        {
            var k = _liste[i];
            // Unverändertes bleibt, wie es ist, auch ein gerade nicht lesbares Passwort.
            if (_passwoerter[k.Id] is { } p && p != Einstellungen.PasswortOeffnen(k.PasswortGeschuetzt))
                _liste[i] = k with { PasswortGeschuetzt = Einstellungen.PasswortSchuetzen(p) };
        }
        DialogResult = DialogResult.OK;
    }

    private void Melden(string text) => MessageBox.Show(this, text, Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { foreach (var b in _bilder.Values) b.Dispose(); _bilder.Clear(); }
    }
}
