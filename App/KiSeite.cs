using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Was die KI-Seite vom Hauptfenster braucht.</summary>
internal sealed record DruckKontext(Filament Filament, Drucker Drucker, GcodeInfo? Datei, string Dateiname, OctoPrintClient? Pi);

/// <summary>Tab „KI“: Foto und Frage zusammenstellen, Vorschau zeigen, erst auf Klick senden.</summary>
internal sealed class KiSeite : TabPage
{
    private readonly PictureBox _bild = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _bildHinweis = new() { AutoSize = true, Text = "Foto hierher ziehen, wählen oder einfügen." };
    private readonly Button _waehlen = new() { Text = "Foto wählen …", AutoSize = true };
    private readonly Button _einfuegen = new() { Text = "Einfügen", AutoSize = true };
    private readonly Button _kamera = new() { Text = "Kamerabild", AutoSize = true };
    private readonly Button _entfernen = new() { Text = "Entfernen", AutoSize = true, Enabled = false };
    private readonly TextBox _frage = new() { Dock = DockStyle.Fill, Multiline = true, MaxLength = 2000, PlaceholderText = "Zum Beispiel: Der Schornstein ist beim Abnehmen abgebrochen." };
    private readonly ComboBox _druck = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 460, DropDownWidth = 560 };
    private readonly Button _neuLaden = new() { Text = "Neu laden", AutoSize = true };
    private readonly TextBox _vorschau = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button _senden = new() { Text = "An Gemini senden", AutoSize = true };
    private readonly Button _schluessel = new() { Text = "Schlüssel …", AutoSize = true };
    private readonly Button _insTagebuch = new() { Text = "Ins Tagebuch", AutoSize = true };
    private readonly CheckBox _erfahrungen = new() { Text = "Bewertete Drucke aus dem Tagebuch mitsenden", AutoSize = true };
    private readonly Label _stand = new() { AutoSize = true };
    private readonly RichTextBox _antwort = new() { Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false };

    private readonly Func<DruckKontext> _kontext;
    private readonly Func<Einstellungen> _einstellungen;
    private readonly Action _speichern;
    private readonly Tagebuch _tagebuch;
    private readonly CancellationToken _ende;
    private byte[]? _jpeg;
    /// <summary>Letzte Antwort, solange Foto, Frage und Druck noch dieselben sind.</summary>
    private KiAntwort? _letzteAntwort;
    private bool _holtKamera;
    private bool _sendet, _fuellt, _listeLaeuft;
    private IReadOnlyList<PiDatei> _piDateien = [];
    private GcodeInfo? _piInfo;
    private string _druckStand = "";
    private int _leseNr;
    private bool _liest;

    /// <summary>Eintrag der Auswahl. Ohne Pi-Datei ist es „nicht angegeben“ oder die Datei aus dem Tab „Assistent“.</summary>
    private sealed record Wahl(string Text, PiDatei? Pi = null, bool Assistent = false)
    {
        public override string ToString() => Text;
        public bool Gleich(Wahl? w) => w is not null && w.Assistent == Assistent && w.Pi?.Pfad == Pi?.Pfad;
    }

    public KiSeite(Func<DruckKontext> kontext, Func<Einstellungen> einstellungen, Action speichern, Tagebuch tagebuch, CancellationToken ende) : base("KI")
    {
        (_kontext, _einstellungen, _speichern, _tagebuch, _ende) = (kontext, einstellungen, speichern, tagebuch, ende);
        Padding = new Padding(8);
        AllowDrop = true;
        Controls.Add(Bauen());

        // Das Antwortfeld nimmt Gezogenes sonst selbst entgegen und lehnt Fotos ab.
        _antwort.AllowDrop = true;
        foreach (Control c in new Control[] { this, _antwort })
        {
            c.DragEnter += (_, a) => a.Effect = Ablage.Wirkung(a);
            c.DragOver += (_, a) => a.Effect = Ablage.Wirkung(a);
            c.DragDrop += (_, a) => { if (a.Data is { } d) Uebernehmen(d); };
        }
        _waehlen.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Bilder|*.jpg;*.jpeg;*.png;*.bmp;*.gif|Alle Dateien|*.*" };
            if (d.ShowDialog(this) == DialogResult.OK) Setze(() => Foto.Laden(d.FileName));
        };
        _einfuegen.Click += (_, _) => Einfuegen();
        _kamera.Click += async (_, _) => await KameraAsync();
        _entfernen.Click += (_, _) => Setze(null);
        _frage.TextChanged += (_, _) => { _letzteAntwort = null; Aktualisieren(); };
        _druck.SelectedIndexChanged += async (_, _) => { if (!_fuellt) { _letzteAntwort = null; await DruckGewaehltAsync(); } };
        _insTagebuch.Click += (_, _) => InsTagebuch();
        _erfahrungen.Click += (_, _) => { _einstellungen().KiErfahrungen = _erfahrungen.Checked; _speichern(); Aktualisieren(); };
        _tagebuch.Geaendert += () => { if (_erfahrungen.Checked) Aktualisieren(); };
        _neuLaden.Click += async (_, _) => await ListeLadenAsync();
        VisibleChanged += async (_, _) => { if (Visible) await ListeLadenAsync(); };
        ListeFuellen();
        _schluessel.Click += (_, _) => SchluesselEingeben();
        _senden.Click += async (_, _) => await SendenAsync();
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

        var links = Spalte((Zeile(_waehlen, _einfuegen, _kamera, _entfernen), SizeType.AutoSize, 0), (_bildHinweis, SizeType.AutoSize, 0), (_bild, SizeType.Percent, 100));
        var rechts = Spalte(
            (Text("Was ist passiert, oder was stört dich? (Die KI übersieht sonst leicht das Wichtigste.)"), SizeType.AutoSize, 0), (_frage, SizeType.Absolute, 60),
            (Text("Welcher Druck ist auf dem Foto? Dann kennt die KI deine Einstellungen."), SizeType.AutoSize, 0), (Zeile(_druck, _neuLaden), SizeType.AutoSize, 0), (_erfahrungen, SizeType.AutoSize, 0),
            (Text("Genau das wird gesendet, dazu das Foto links:"), SizeType.AutoSize, 0), (_vorschau, SizeType.Percent, 35),
            (Zeile(_senden, _insTagebuch, _schluessel, _stand), SizeType.AutoSize, 0),
            (_antwort, SizeType.Percent, 65));
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        t.Controls.Add(links, 0, 0);
        t.Controls.Add(rechts, 1, 0);
        return t;
    }

    /// <summary>Vorschau und Knöpfe neu setzen, etwa nach Wechsel von Filament oder Datei.</summary>
    public void Aktualisieren()
    {
        var k = _kontext();
        ListeFuellen();
        _erfahrungen.Checked = _einstellungen().KiErfahrungen;
        var erfahrungen = _erfahrungen.Checked ? _tagebuch.Erfahrungen(k.Filament.Name, k.Drucker.Name) : "";
        _vorschau.Text = KiTexte.Baue(_frage.Text, k.Filament, k.Drucker, Einstellungen(k), erfahrungen).ReplaceLineEndings();
        bool da = _einstellungen().KiSchluessel() is not null;
        _senden.Enabled = da && !_sendet && !_liest;
        if (!_sendet) _stand.Text = _liest || _druckStand.Length > 0 ? _druckStand : da ? "Bereit" : "Noch kein Schlüssel eingetragen";
    }

    private GcodeInfo? Einstellungen(DruckKontext k) => _druck.SelectedItem switch
    {
        Wahl { Assistent: true } => k.Datei,
        Wahl { Pi: not null } => _piInfo,
        _ => null,
    };

    /// <summary>Baut die Auswahl neu auf und behält den gewählten Druck, solange es ihn noch gibt.</summary>
    private void ListeFuellen()
    {
        var k = _kontext();
        var neu = new List<Wahl> { new("Nicht angegeben, ohne Einstellungen senden") };
        if (k.Datei is not null) neu.Add(new($"Aus dem Tab „Assistent“: {Kurz(k.Dateiname)}", Assistent: true));
        neu.AddRange(_piDateien.Take(50).Select(d => new Wahl(
            $"{Kurz(d.Name)}  ({(d.Gedruckt is { } g ? $"{(d.Erfolg ? "gedruckt" : "abgebrochen")} {g.LocalDateTime:dd.MM. HH:mm}" : (d.Hochgeladen is { } h ? $"hochgeladen {h.LocalDateTime:dd.MM. HH:mm}, " : "") + "kein Druck verzeichnet")})", d)));
        if (neu.SequenceEqual(_druck.Items.Cast<Wahl>())) return;

        var alt = _druck.SelectedItem as Wahl;
        int i = neu.FindIndex(w => w.Gleich(alt));
        _fuellt = true;
        _druck.Items.Clear();
        _druck.Items.AddRange([.. neu]);
        _druck.SelectedIndex = Math.Max(0, i);
        _fuellt = false;
        if (i < 0) { _leseNr++; _liest = false; _piInfo = null; }
    }

    private async Task ListeLadenAsync()
    {
        if (_listeLaeuft || _liest) return;
        if (_kontext().Pi is not { } pi) { _druckStand = "Für die Liste erst im Tab „Assistent“ verbinden"; Aktualisieren(); return; }
        _listeLaeuft = true;
        _neuLaden.Enabled = false;
        try
        {
            _piDateien = await pi.DateienAsync(_ende);
            _druckStand = "";
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { return; }
        catch (Exception ex) { _druckStand = "Liste vom Pi nicht lesbar: " + ex.Message; }
        finally { _listeLaeuft = false; if (!IsDisposed) _neuLaden.Enabled = true; }
        if (!IsDisposed) Aktualisieren();
    }

    private async Task DruckGewaehltAsync()
    {
        int nr = ++_leseNr;   // eine spätere Auswahl macht diese hier ungültig
        _piInfo = null;
        _druckStand = "";
        _liest = false;
        if (_druck.SelectedItem is Wahl { Pi: { } d } && _kontext().Pi is { } pi)
        {
            _liest = true;
            _druckStand = "Lese Einstellungen vom Pi …";
            Aktualisieren();
            GcodeInfo? info = null;
            var stand = "";
            try { info = await Task.Run(() => pi.DateiLesenAsync("local", d.Pfad, _ende)); }
            catch (OperationCanceledException) when (_ende.IsCancellationRequested) { return; }
            catch (Exception ex) { stand = "Einstellungen nicht lesbar: " + ex.Message; }
            if (IsDisposed || nr != _leseNr) return;
            (_piInfo, _druckStand, _liest) = (info, stand, false);
        }
        Aktualisieren();
    }

    private static string Kurz(string s) => s.Length <= 40 ? s : s[..37] + "…";

    private void Setze(Func<byte[]>? laden, string? hinweis = null)
    {
        try
        {
            var neu = laden?.Invoke();
            var alt = _bild.Image;
            _bild.Image = neu is null ? null : Image.FromStream(new MemoryStream(neu));
            alt?.Dispose();
            _jpeg = neu;
            _letzteAntwort = null;
            _entfernen.Enabled = neu is not null;
            _bildHinweis.Text = neu is null ? "Foto hierher ziehen, wählen oder einfügen." : hinweis ?? $"{neu.Length / 1024} KB, verkleinert und ohne Aufnahmeort";
        }
        // GDI+ meldet unbekannte Formate wie HEIC als ArgumentException oder OutOfMemoryException.
        catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException and not System.Runtime.InteropServices.COMException)
        { Melden("Dieses Bildformat geht nicht. Bitte nimm JPG oder PNG. HEIC-Fotos vom iPhone musst du vorher umwandeln."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { Melden("Das Foto ließ sich nicht öffnen. Kommt es vom Handy, entsperre es und versuch es noch einmal.\n\n" + ex.Message); }
    }

    private async Task KameraAsync()
    {
        if (_holtKamera) return;
        if (_kontext().Pi is not { } pi) { Melden("Für das Kamerabild erst im Tab „Assistent“ mit OctoPrint verbinden."); return; }
        _holtKamera = true;
        _kamera.Enabled = false;
        _bildHinweis.Text = "Hole das Bild von der Kamera …";
        try
        {
            var bild = await Foto.VonKameraAsync(pi, _ende);
            if (!IsDisposed) Setze(() => bild, $"Kamerabild von {DateTime.Now:HH:mm} Uhr, {bild.Length / 1024} KB");
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _bildHinweis.Text = "Kein neues Kamerabild.";
            Melden("Das Kamerabild ließ sich nicht holen.\n\n" + ex.Message);
        }
        finally { _holtKamera = false; if (!IsDisposed) _kamera.Enabled = true; }
    }

    private void InsTagebuch()
    {
        if (_liest) { Melden("Einen Moment noch, die Einstellungen werden gerade vom Pi gelesen."); return; }
        var k = _kontext();
        var pi = (_druck.SelectedItem as Wahl)?.Pi;
        var datei = _druck.SelectedItem switch { Wahl { Assistent: true } => k.Dateiname, Wahl { Pi: { } d } => d.Name, _ => "" };
        var notiz = _frage.Text.Trim();
        if (_letzteAntwort is { } a) notiz = (notiz + "\nVorschlag der KI: " + a.Vorschlag).Trim();
        if (_jpeg is null && notiz.Length == 0 && datei.Length == 0) { Melden("Es gibt noch nichts einzutragen. Wähle zuerst ein Foto oder einen Druck."); return; }

        var alt = _tagebuch.OffenerZu(datei);
        var e = alt is null
            ? Eintrag.Neu(pi?.Gedruckt?.LocalDateTime ?? DateTime.Now, datei, k.Drucker.Name, k.Filament.Name, Einstellungen(k)) with { Notiz = notiz }
            : alt with { Notiz = (alt.Notiz + "\n" + notiz).Trim() };
        try
        {
            _tagebuch.Speichern(e, _jpeg);
            Melden(alt is null ? "Eingetragen. Wie der Druck geworden ist, bewertest du im Tab „Tagebuch“." : "Der offene Eintrag zu diesem Druck ist ergänzt. Bewerten kannst du ihn im Tab „Tagebuch“.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Melden("Der Eintrag ließ sich nicht speichern.\n\n" + ex.Message); }
    }

    private void Einfuegen()
    {
        if (Clipboard.GetDataObject() is { } d && Ablage.HatFoto(d)) Uebernehmen(d);
        else Melden("In der Zwischenablage ist kein Bild.");
    }

    private void Uebernehmen(IDataObject d)
    {
        // Vom Handy kann das Kopieren einen Moment dauern.
        UseWaitCursor = true;
        try { Setze(() => Ablage.Foto(d) ?? throw new IOException("Darin war kein Foto.")); }
        finally { UseWaitCursor = false; }
    }

    private void SchluesselEingeben()
    {
        using var d = new SchluesselDialog();
        if (d.ShowDialog(this) != DialogResult.OK) return;
        _einstellungen().SetzeKiSchluessel(d.Schluessel);
        _speichern();
        Aktualisieren();
    }

    private async Task SendenAsync()
    {
        var e = _einstellungen();
        if (_sendet || e.KiSchluessel() is not { } schluessel) return;
        // Festhalten, was die Vorschau in diesem Moment zeigt.
        var frage = new KiFrage(_vorschau.Text, _jpeg);
        var k = _kontext();
        var (text, datei) = (_frage.Text, Einstellungen(k));
        _sendet = true;
        _senden.Enabled = false;
        _stand.Text = "Gemini überlegt …";
        _antwort.Clear();
        _letzteAntwort = null;
        try
        {
            using var ki = new GeminiAnbieter(schluessel, e.KiModell);
            var a = await ki.FragenAsync(frage, _ende);
            if (IsDisposed) return;
            Zeige(a, text, KiTexte.Warnung(a, k.Filament, k.Drucker, text, datei));
            // Nur merken, wenn die Antwort noch zu dem gehört, was jetzt zu sehen ist.
            if (frage.BildJpeg == _jpeg && text == _frage.Text && datei == Einstellungen(_kontext())) _letzteAntwort = a;
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { }
        catch (KiFehler ex) { if (!IsDisposed) _antwort.Text = ex.Message; }
        finally
        {
            _sendet = false;
            if (!IsDisposed) Aktualisieren();
        }
    }

    private void Zeige(KiAntwort a, string text, string? warnung)
    {
        void Absatz(string zeile, bool fett = false, Color? farbe = null)
        {
            _antwort.SelectionStart = _antwort.TextLength;
            using var schrift = new Font(Font, fett ? FontStyle.Bold : FontStyle.Regular);
            _antwort.SelectionFont = schrift;
            _antwort.SelectionColor = farbe ?? _antwort.ForeColor;
            _antwort.AppendText(zeile + "\n");
        }
        void Liste(string titel, IReadOnlyList<string> punkte)
        {
            if (punkte.Count == 0) return;
            Absatz("\n" + titel, fett: true);
            foreach (var p in punkte) Absatz("• " + p);
        }
        _antwort.Clear();
        Absatz("Deine Frage: " + (text.Trim().Length > 0 ? text.Trim() : KiTexte.FrageStandard) + "\n", farbe: SystemColors.GrayText);
        Absatz(a.Vorschlag, fett: true);
        if (a.Begruendung.Length > 0) Absatz(a.Begruendung);
        if (a.Nachteil.Length > 0) Absatz("Nachteil: " + a.Nachteil);
        if (warnung is not null) Absatz("\n⚠ " + warnung, fett: true, farbe: Color.OrangeRed);
        Liste("Sicher zu sehen", a.Sicher);
        Liste("Vielleicht", a.Vielleicht);
        Liste("Auf dem Foto nicht erkennbar", a.NichtErkennbar);
        Absatz("\nDie KI kann sich irren. Ändere nur eine Sache und drucke dann einen neuen Test.");
        _antwort.Select(0, 0);
        _antwort.ScrollToCaret();
    }

    private void Melden(string text) => MessageBox.Show(this, text, Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information);
}
