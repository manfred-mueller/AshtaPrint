using System.Runtime.InteropServices;
using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Tab „Tagebuch“: Einstellungen, Foto, Ergebnis und Notiz je Druck, nur auf diesem PC.</summary>
internal sealed class TagebuchSeite : TabPage
{
    private readonly ListView _liste = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, HeaderStyle = ColumnHeaderStyle.Nonclickable };
    private readonly Button _neu = new() { Text = "Neuer Eintrag …", AutoSize = true };
    private readonly Button _loeschen = new() { Text = "Löschen …", AutoSize = true };
    private readonly Label _kopf = new() { AutoSize = true, Margin = new Padding(3, 6, 3, 6) };
    private readonly ComboBox _ergebnis = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly TextBox _notiz = new() { Dock = DockStyle.Fill, Multiline = true, MaxLength = 4000, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Was lief gut, was würdest du ändern?" };
    private readonly TextBox _werte = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly PictureBox _bild = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
    private readonly Button _foto = new() { Text = "Foto wählen …", AutoSize = true };
    private readonly Button _einfuegen = new() { Text = "Einfügen", AutoSize = true };
    private readonly Button _kamera = new() { Text = "Kamerabild", AutoSize = true };
    private readonly Label _stand = new() { AutoSize = true };
    private readonly System.Windows.Forms.Timer _spaeter = new() { Interval = 800 };

    private readonly Func<DruckKontext> _kontext;
    private readonly Tagebuch _buch;
    private readonly CancellationToken _ende;
    private Eintrag? _e;
    private bool _fuellt, _holtKamera;

    public TagebuchSeite(Func<DruckKontext> kontext, Tagebuch buch, CancellationToken ende) : base("Tagebuch")
    {
        (_kontext, _buch, _ende) = (kontext, buch, ende);
        Padding = new Padding(8);
        AllowDrop = true;
        _liste.Columns.Add("Datum", 120);
        _liste.Columns.Add("Druck", 170);
        _liste.Columns.Add("Material", 70);
        _liste.Columns.Add("Ergebnis", 90);
        _ergebnis.Items.AddRange(["Noch offen", "Gut", "Brauchbar", "Misslungen"]);
        Controls.Add(Bauen());

        DragEnter += (_, a) => a.Effect = _e is null ? DragDropEffects.None : Ablage.Wirkung(a);
        DragDrop += (_, a) => { if (a.Data is { } d) SetzeFoto(() => Ablage.Foto(d)); };
        _liste.SelectedIndexChanged += (_, _) => { if (!_fuellt) Waehle(_liste.SelectedItems.Count > 0 ? (string)_liste.SelectedItems[0].Tag! : null); };
        _neu.Click += (_, _) => Neu();
        _loeschen.Click += (_, _) => Loeschen();
        _ergebnis.SelectedIndexChanged += (_, _) => { if (!_fuellt) Sichern(); };
        _notiz.TextChanged += (_, _) => { if (!_fuellt) { _spaeter.Stop(); _spaeter.Start(); } };
        _spaeter.Tick += (_, _) => Sichern();
        _foto.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Bilder|*.jpg;*.jpeg;*.png;*.bmp;*.gif|Alle Dateien|*.*" };
            if (d.ShowDialog(this) == DialogResult.OK) SetzeFoto(() => Foto.Laden(d.FileName));
        };
        _einfuegen.Click += (_, _) =>
        {
            if (Clipboard.GetDataObject() is { } d && Ablage.HatFoto(d)) SetzeFoto(() => Ablage.Foto(d));
            else Melden("In der Zwischenablage ist kein Bild.");
        };
        _kamera.Click += async (_, _) => await KameraAsync();
        _buch.Geaendert += Fuellen;
        VisibleChanged += (_, _) => { if (!Visible) Sichern(); };
        Zeige();
    }

    private Control Bauen()
    {
        static FlowLayoutPanel Zeile(params Control[] c)
        {
            var z = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            foreach (var x in c) { x.Anchor = AnchorStyles.Left; z.Controls.Add(x); }
            return z;
        }
        static TableLayoutPanel Spalte(params (Control c, SizeType art, float h)[] zeilen)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = zeilen.Length };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < zeilen.Length; i++) { t.RowStyles.Add(new RowStyle(zeilen[i].art, zeilen[i].h)); t.Controls.Add(zeilen[i].c, 0, i); }
            return t;
        }
        static Label Text(string s) => new() { Text = s, AutoSize = true, Margin = new Padding(3, 6, 3, 2) };

        var links = Spalte((Zeile(_neu, _loeschen), SizeType.AutoSize, 0), (_liste, SizeType.Percent, 100));
        var rechts = Spalte(
            (_kopf, SizeType.AutoSize, 0),
            (Zeile(Text("Ergebnis:"), _ergebnis, _stand), SizeType.AutoSize, 0),
            (Text("Notiz:"), SizeType.AutoSize, 0), (_notiz, SizeType.Percent, 22),
            (Text("Einstellungen:"), SizeType.AutoSize, 0), (_werte, SizeType.Percent, 28),
            (Zeile(_foto, _einfuegen, _kamera), SizeType.AutoSize, 0),
            (_bild, SizeType.Percent, 50));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        t.Controls.Add(links, 0, 0);
        t.Controls.Add(rechts, 1, 0);
        return t;
    }

    private static string Wort(Ergebnis r) => r == Ergebnis.Offen ? "Noch offen" : r.ToString();

    /// <summary>Liste neu aufbauen, der gewählte Eintrag bleibt gewählt.</summary>
    public void Fuellen()
    {
        var alt = _e?.Id;
        _fuellt = true;
        _liste.BeginUpdate();
        _liste.Items.Clear();
        foreach (var e in _buch.Eintraege)
            _liste.Items.Add(new ListViewItem([e.Zeit.ToString("dd.MM.yyyy HH:mm"), e.Datei.Length > 0 ? e.Datei : "Ohne Datei", e.Filament, Wort(e.Ergebnis)]) { Tag = e.Id, Selected = e.Id == alt });
        _liste.EndUpdate();
        _fuellt = false;
        // Ein anderer Tab kann den gewählten Eintrag ergänzt haben.
        var jetzt = _buch.Eintraege.FirstOrDefault(e => e.Id == alt);
        if (jetzt == _e) return;
        _e = jetzt;
        Zeige();
    }

    private void Waehle(string? id)
    {
        // Beim Wechsel meldet die Liste kurz „nichts gewählt“. Der bisherige Eintrag bleibt dann stehen.
        if (id is null || id == _e?.Id) return;
        Sichern();
        _e = _buch.Eintraege.FirstOrDefault(e => e.Id == id);
        Zeige();
    }

    private void Zeige()
    {
        _fuellt = true;
        bool da = _e is not null;
        foreach (var c in new Control[] { _ergebnis, _notiz, _foto, _einfuegen, _loeschen }) c.Enabled = da;
        _kamera.Enabled = da && !_holtKamera;
        _kopf.Text = _e is { } e
            ? $"{(e.Datei.Length > 0 ? e.Datei : "Ohne Datei")}\n{e.Zeit:dd.MM.yyyy HH:mm}, {e.Drucker}, {e.Filament}".Replace("&", "&&")
            : "Halte hier fest, wie deine Drucke geworden sind. „Neuer Eintrag …“ übernimmt die Einstellungen aus der Druckdatei.";
        _ergebnis.SelectedIndex = (int)(_e?.Ergebnis ?? Ergebnis.Offen);
        _notiz.Text = _e?.Notiz.ReplaceLineEndings() ?? "";
        _werte.Text = _e is null ? "" : _e.Einstellungen.Count > 0 ? string.Join(Environment.NewLine, _e.Einstellungen) : "Nicht bekannt";
        _stand.Text = "";
        var alt = _bild.Image;
        _bild.Image = null;
        alt?.Dispose();
        try { if (_e is { } x && _buch.Foto(x) is { } b) _bild.Image = Image.FromStream(new MemoryStream(b)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { _stand.Text = "Foto nicht lesbar"; }
        _fuellt = false;
    }

    /// <summary>Ergebnis und Notiz speichern, falls sie sich geändert haben.</summary>
    public void Sichern()
    {
        _spaeter.Stop();
        if (_e is not { } e) return;
        var neu = e with { Ergebnis = (Ergebnis)_ergebnis.SelectedIndex, Notiz = _notiz.Text.ReplaceLineEndings("\n") };
        if (neu.Ergebnis != e.Ergebnis || neu.Notiz != e.Notiz) Speichern(neu);
    }

    private bool Speichern(Eintrag neu, byte[]? foto = null)
    {
        var alt = _e;
        // Schon jetzt setzen: Die Liste baut sich beim Speichern neu auf und soll das Eingabefeld in Ruhe lassen.
        _e = foto is null ? neu : neu with { HatFoto = true };
        try { _buch.Speichern(neu, foto); _stand.Text = "Gespeichert"; return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _e = alt; _stand.Text = "Nicht gespeichert: " + ex.Message; return false; }
    }

    private void Neu()
    {
        Sichern();
        using var d = new EintragDialog(_kontext(), _ende);
        if (d.ShowDialog(this) != DialogResult.OK || d.Ergebnis is not { } e) return;
        if (Speichern(e)) { Zeige(); _notiz.Focus(); }
        else Melden(_stand.Text);
    }

    private void Loeschen()
    {
        if (_e is not { } e) return;
        if (MessageBox.Show(this, "Diesen Eintrag mit Notiz und Foto löschen? Das lässt sich nicht rückgängig machen.", Program.Titel, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _spaeter.Stop();
        try { _buch.Loeschen(e); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Melden("Löschen ging nicht.\n\n" + ex.Message); }
    }

    private void SetzeFoto(Func<byte[]?> laden)
    {
        if (_e is null) return;
        Sichern();
        UseWaitCursor = true;
        try
        {
            if (laden() is not { } b) { Melden("Darin war kein Foto."); return; }
            if (Speichern(_e, b)) Zeige();
        }
        catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or ExternalException and not COMException)
        { Melden("Dieses Bildformat geht nicht. Bitte nimm JPG oder PNG. HEIC-Fotos vom iPhone musst du vorher umwandeln."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        { Melden("Das Foto ließ sich nicht öffnen.\n\n" + ex.Message); }
        finally { UseWaitCursor = false; }
    }

    private async Task KameraAsync()
    {
        if (_e?.Id is not { } id) return;
        if (_kontext().Pi is not { } pi) { Melden("Für das Kamerabild erst im Tab „Assistent“ mit OctoPrint verbinden."); return; }
        _holtKamera = true;
        _kamera.Enabled = false;
        _stand.Text = "Hole das Bild von der Kamera …";
        try
        {
            var bild = await Foto.VonKameraAsync(pi, _ende);
            if (IsDisposed) return;
            // Wurde inzwischen ein anderer Eintrag gewählt, gehört das Bild nicht dorthin.
            if (_e?.Id == id) SetzeFoto(() => bild);
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { return; }
        catch (Exception ex) { if (!IsDisposed) { _stand.Text = ""; Melden("Das Kamerabild ließ sich nicht holen.\n\n" + ex.Message); } }
        finally { _holtKamera = false; if (!IsDisposed) _kamera.Enabled = _e is not null; }
    }

    private void Melden(string text) => MessageBox.Show(this, text, Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information);

    protected override void Dispose(bool disposing)
    {
        if (disposing) _spaeter.Dispose();
        base.Dispose(disposing);
    }
}
