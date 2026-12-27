using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Was die KI-Seite vom Hauptfenster braucht.</summary>
internal sealed record DruckKontext(Filament Filament, Drucker Drucker, GcodeInfo? Datei, string Dateiname);

/// <summary>Tab „KI“: Foto und Frage zusammenstellen, Vorschau zeigen, erst auf Klick senden.</summary>
internal sealed class KiSeite : TabPage
{
    private readonly PictureBox _bild = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _bildHinweis = new() { AutoSize = true, Text = "Foto hierher ziehen, wählen oder einfügen." };
    private readonly Button _waehlen = new() { Text = "Foto wählen …", AutoSize = true };
    private readonly Button _einfuegen = new() { Text = "Einfügen", AutoSize = true };
    private readonly Button _entfernen = new() { Text = "Entfernen", AutoSize = true, Enabled = false };
    private readonly TextBox _frage = new() { Dock = DockStyle.Fill, Multiline = true, MaxLength = 2000, PlaceholderText = "Zum Beispiel: Der Arm ist beim Benutzen gebrochen." };
    private readonly CheckBox _mitDatei = new() { AutoSize = true, Checked = true, Enabled = false };
    private readonly TextBox _vorschau = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button _senden = new() { Text = "An Gemini senden", AutoSize = true };
    private readonly Button _schluessel = new() { Text = "Schlüssel …", AutoSize = true };
    private readonly Label _stand = new() { AutoSize = true };
    private readonly RichTextBox _antwort = new() { Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false };

    private readonly Func<DruckKontext> _kontext;
    private readonly Func<Einstellungen> _einstellungen;
    private readonly Action _speichern;
    private readonly CancellationToken _ende;
    private byte[]? _jpeg;
    private bool _sendet;

    public KiSeite(Func<DruckKontext> kontext, Func<Einstellungen> einstellungen, Action speichern, CancellationToken ende) : base("KI")
    {
        (_kontext, _einstellungen, _speichern, _ende) = (kontext, einstellungen, speichern, ende);
        Padding = new Padding(8);
        AllowDrop = true;
        Controls.Add(Bauen());

        // Das Antwortfeld nimmt Gezogenes sonst selbst entgegen und lehnt Fotos ab.
        _antwort.AllowDrop = true;
        foreach (Control c in new Control[] { this, _antwort })
        {
            c.DragEnter += (_, a) => a.Effect = Wirkung(a);
            c.DragOver += (_, a) => a.Effect = Wirkung(a);
            c.DragDrop += (_, a) => { if (a.Data is { } d) Uebernehmen(d); };
        }
        _waehlen.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Bilder|*.jpg;*.jpeg;*.png;*.bmp;*.gif|Alle Dateien|*.*" };
            if (d.ShowDialog(this) == DialogResult.OK) Setze(() => Foto.Laden(d.FileName));
        };
        _einfuegen.Click += (_, _) => Einfuegen();
        _entfernen.Click += (_, _) => Setze(null);
        _frage.TextChanged += (_, _) => Aktualisieren();
        _mitDatei.CheckedChanged += (_, _) => Aktualisieren();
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

        var links = Spalte((Zeile(_waehlen, _einfuegen, _entfernen), SizeType.AutoSize, 0), (_bildHinweis, SizeType.AutoSize, 0), (_bild, SizeType.Percent, 100));
        var rechts = Spalte(
            (Text("Was ist passiert, oder was stört dich? (Die KI übersieht sonst leicht das Wichtigste.)"), SizeType.AutoSize, 0), (_frage, SizeType.Absolute, 60),
            (_mitDatei, SizeType.AutoSize, 0),
            (Text("Genau das wird gesendet, dazu das Foto links:"), SizeType.AutoSize, 0), (_vorschau, SizeType.Percent, 35),
            (Zeile(_senden, _schluessel, _stand), SizeType.AutoSize, 0),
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
        _mitDatei.Enabled = k.Datei is not null;
        _mitDatei.Text = k.Datei is null
            ? "Einstellungen mitschicken (dafür erst im Tab „Assistent“ die Datei prüfen)"
            : $"Einstellungen aus {Kurz(k.Dateiname)} mitschicken";
        _vorschau.Text = KiTexte.Baue(_frage.Text, k.Filament, k.Drucker, _mitDatei.Checked ? k.Datei : null).ReplaceLineEndings();
        bool da = _einstellungen().KiSchluessel() is not null;
        _senden.Enabled = da && !_sendet;
        if (!_sendet) _stand.Text = da ? "Bereit" : "Noch kein Schlüssel eingetragen";
    }

    private static string Kurz(string s) => s.Length <= 40 ? s : s[..37] + "…";

    private void Setze(Func<byte[]>? laden)
    {
        try
        {
            var neu = laden?.Invoke();
            var alt = _bild.Image;
            _bild.Image = neu is null ? null : Image.FromStream(new MemoryStream(neu));
            alt?.Dispose();
            _jpeg = neu;
            _entfernen.Enabled = neu is not null;
            _bildHinweis.Text = neu is null ? "Foto hierher ziehen, wählen oder einfügen." : $"{neu.Length / 1024} KB, verkleinert und ohne Aufnahmeort";
        }
        // GDI+ meldet unbekannte Formate wie HEIC als ArgumentException oder OutOfMemoryException.
        catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException and not System.Runtime.InteropServices.COMException)
        { Melden("Dieses Bildformat geht nicht. Bitte nimm JPG oder PNG. HEIC-Fotos vom iPhone musst du vorher umwandeln."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { Melden("Das Foto ließ sich nicht öffnen. Kommt es vom Handy, entsperre es und versuch es noch einmal.\n\n" + ex.Message); }
    }

    private void Einfuegen()
    {
        if (Clipboard.GetDataObject() is { } d && Ablage.HatFoto(d)) Uebernehmen(d);
        else Melden("In der Zwischenablage ist kein Bild.");
    }

    private static DragDropEffects Wirkung(DragEventArgs a) =>
        !Ablage.HatFoto(a.Data) ? DragDropEffects.None
        : a.AllowedEffect.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
        : a.AllowedEffect & DragDropEffects.Link;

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
        var (text, datei) = (_frage.Text, _mitDatei.Checked ? k.Datei : null);
        _sendet = true;
        _senden.Enabled = false;
        _stand.Text = "Gemini überlegt …";
        _antwort.Clear();
        try
        {
            using var ki = new GeminiAnbieter(schluessel, e.KiModell);
            var a = await ki.FragenAsync(frage, _ende);
            if (!IsDisposed) Zeige(a, text, KiTexte.Warnung(a, k.Filament, k.Drucker, text, datei));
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
