using System.Diagnostics;
using System.Text.Json;
using AshtaPrint.Kern;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AshtaPrint;

internal sealed class Hauptfenster : Form
{
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private Uri? _webBasis;
    private readonly Startbild _startbild = new();
    private int _webSuche;
    private bool _navigiert;
    private bool _webBereit;
    private const string SucheText = "Suche OctoPrint …";
    private ulong _webNavigation;
    private bool _seiteDa;
    private readonly TextBox _adresse = new() { Width = 240 };
    private readonly Button _verbinden = new() { Text = "Verbinden", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Margin = new Padding(3, 8, 3, 8) };
    private readonly ComboBox _filament = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly Button _drucker = new() { AutoSize = true, MinimumSize = new Size(180, 0) };
    private readonly Button _eigener = new() { Text = "Eigener Drucker …", AutoSize = true };
    private readonly Button _erklaeren = new() { Text = "Fehler erklären …", AutoSize = true };
    private readonly Button _vomPc = new() { Text = "Datei vom PC prüfen …", AutoSize = true };
    private readonly Button _vomPi = new() { Text = "Gewählte Datei in OctoPrint prüfen", AutoSize = true, Enabled = false };
    private readonly Button _startcheck = new() { Text = "Startcheck …", AutoSize = true };
    private readonly Button _ausschalten = new() { Text = "Alles ausschalten …", AutoSize = true, Enabled = false };
    private readonly Button _hochladen = new() { Text = "Hochladen", AutoSize = true, Enabled = false };
    private readonly Button _drucken = new() { Text = "Hochladen und drucken …", AutoSize = true, Enabled = false };
    private readonly Label _hochStand = new() { AutoSize = true };
    private readonly Label _dateiKopf = new() { AutoSize = true, Margin = new Padding(3, 8, 3, 8), Text = "Noch keine Datei geprüft. Du kannst eine G-Code-Datei auch hierher ziehen." };
    private readonly ListView _befunde = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, MultiSelect = false };
    private readonly TextBox _erklaerung = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly System.Windows.Forms.Timer _takt = new() { Interval = 5000 };
    private readonly CancellationTokenSource _ende = new();

    private readonly KiSeite _ki;
    private readonly KamerasTab _kameras;
    private readonly Tagebuch _tagebuch = new(Path.Combine(Einstellungen.Ordner, "Tagebuch"));
    private readonly TagebuchSeite _tagebuchSeite;
    private Einstellungen _e = new();
    private bool _speichernErlaubt = true;
    private bool _geladen;
    private OctoPrintClient? _client;
    private DruckStatus? _letzter;
    private GcodeInfo? _info;
    private string _infoName = "";
    /// <summary>Die geprüfte Datei auf dem PC. Größe und Zeit zeigen, ob sie seit der Prüfung verändert wurde.</summary>
    private sealed record PcDatei(string Pfad, long Laenge, DateTime Geaendert);
    private PcDatei? _pcDatei;
    /// <summary>Die geprüfte Datei, so wie sie nach dem Hochladen auf dem Pi liegt.</summary>
    private PiStand? _aufPi;
    private bool _laedtHoch;
    private int _pruefLauf;
    private readonly Restzeit _restzeit = new();
    private readonly TabControl _tabs;
    private readonly TabPage _tabWeb, _tabDrucken;
    private readonly string? _startDatei;
    private bool _fragtGerade;
    private bool _nachDruckAus, _ausschaltDialog;
    private AusschaltenFenster? _ausschaltLauf;
    private Druckerdisplay? _display;
    private CancellationTokenSource? _displayEnde;
    private readonly DisplayMenue _displayMenue;

    /// <param name="startDatei">Druckdatei, die gleich nach dem Start geprüft wird, zum Beispiel aus Cura.</param>
    public Hauptfenster(string? startDatei = null)
    {
        _startDatei = startDatei;
        Text = Program.Titel;
        using (var symbol = typeof(Hauptfenster).Assembly.GetManifestResourceStream("AshtaPrint.ico")!) Icon = new Icon(symbol);
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(1100, 750);
        MinimumSize = new Size(700, 500);
        StartPosition = FormStartPosition.CenterScreen;

        var tabs = _tabs = new TabControl { Dock = DockStyle.Fill };
        var tabWeb = _tabWeb = new TabPage("OctoPrint");
        tabWeb.Controls.Add(_web);
        tabWeb.Controls.Add(_startbild);
        _startbild.Zeige(SucheText);
        var tabHilfe = _tabDrucken = new TabPage("Drucken") { Padding = new Padding(8), AllowDrop = true };
        tabHilfe.Controls.Add(BaueDrucken());
        tabs.TabPages.Add(tabWeb);
        _kameras = new KamerasTab(new KamerasSeite(() => _e, () => _client, Speichern, _ende.Token), () => _e, Speichern, _ende.Token);
        tabs.TabPages.Add(_kameras);
        tabs.TabPages.Add(tabHilfe);
        _ki = new KiSeite(Kontext, () => _e, Speichern, _tagebuch, _ende.Token);
        tabs.TabPages.Add(_ki);
        _tagebuchSeite = new TagebuchSeite(Kontext, () => _e, Speichern, _tagebuch, _ende.Token);
        tabs.TabPages.Add(_tagebuchSeite);
        _displayMenue = new DisplayMenue(Kontext, () => _e, _tagebuch, _tagebuchSeite.Sichern, VomDisplayAusschalten, _ende.Token);
        Controls.Add(tabs);
        // Nach den Tabs hinzugefügt, damit das Menü darüber Platz bekommt.
        Controls.Add(MainMenuStrip = BaueMenue());

        tabHilfe.DragEnter += (_, a) => a.Effect = Gezogen(a) is null ? DragDropEffects.None : DragDropEffects.Copy;
        tabHilfe.DragDrop += async (_, a) => { if (Gezogen(a) is { } p) await PruefePcAsync(p); };
        _verbinden.Click += async (_, _) => await VerbindenAsync();
        _vomPc.Click += async (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "G-Code|*.gcode;*.gco;*.g|Alle Dateien|*.*" };
            if (d.ShowDialog(this) == DialogResult.OK) await PruefePcAsync(d.FileName);
        };
        _vomPi.Click += async (_, _) => await PruefePiAsync();
        _hochladen.Click += async (_, _) => await HochladenAsync(drucken: false);
        _drucken.Click += async (_, _) => await HochladenAsync(drucken: true);
        _startcheck.Click += async (_, _) => await StartcheckAsync();
        _ausschalten.Click += (_, _) => Ausschalten();
        _erklaeren.Click += (_, _) => FehlerErklaeren();
        _eigener.Click += (_, _) => EigenerDrucker();
        _drucker.Click += (_, _) => DruckerWaehlen();
        _filament.SelectedIndexChanged += (_, _) => { if (_info is not null) ZeigeBefunde(); _ki.Aktualisieren(); };
        _befunde.SelectedIndexChanged += (_, _) =>
            _erklaerung.Text = _befunde.SelectedItems.Count > 0 ? Erklaerung((Befund)_befunde.SelectedItems[0].Tag!) : "";
        _startbild.Versuchen += (_, _) => JetztVersuchen();
        _takt.Tick += async (_, _) => await StatusAsync();
        Load += async (_, _) => await StartAsync();
        // Auch nachträglich: AshtaCam von Hand gestartet, zurück zu AshtaPrint, Reiter ist da.
        Activated += (_, _) => { if (_geladen) _kameras.AshtaCamPruefen(); };
        FormClosing += (_, a) =>
        {
            if (a.CloseReason == CloseReason.UserClosing && WartetAufAusschalten() && MessageBox.Show(this,
                "AshtaPrint soll noch ausschalten. Wenn du es jetzt beendest, passiert das nicht mehr. Trotzdem beenden?",
                Program.Titel, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) { a.Cancel = true; return; }
            Beenden();
        };
    }

    private async void AshtaCamEinrichten()
    {
        _tabs.SelectedTab = _kameras;
        await _kameras.AshtaCamEinrichtenAsync();
    }

    private MenuStrip BaueMenue()
    {
        var cura = new ToolStripMenuItem("Mit &Cura verbinden …", null, (_, _) =>
        {
            using var d = new CuraDialog();
            d.ShowDialog(this);
        });
        // Windows lässt Programme die Standard-App nicht selbst ändern, sobald jemand eine gewählt hat. Es öffnet aber die passende Seite.
        var standard = new ToolStripMenuItem("&G-Code-Dateien immer mit AshtaPrint öffnen …", null, (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppMachine=" + Program.Titel) { UseShellExecute = true })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception ex) { Fehler("Die Windows-Einstellungen ließen sich nicht öffnen.", ex); }
        });
        var beenden = new ToolStripMenuItem("&Beenden", null, (_, _) => Close()) { ShortcutKeyDisplayString = "Alt+F4" };
        var ueber = new ToolStripMenuItem($"&Über {Program.Titel} …", null, (_, _) =>
        {
            using var d = new UeberDialog(ImBrowserOeffnen);
            d.ShowDialog(this);
        });
        var m = new MenuStrip { Font = Font };
        m.Items.Add(new ToolStripMenuItem("&Datei", null, cura, standard, new ToolStripSeparator(), beenden));
        var fehler = new ToolStripMenuItem("&Fehler erklären …", null, (_, _) => FehlerErklaeren());
        var einrichtung = new ToolStripMenuItem("&Einrichtungshilfe …", null, (_, _) => EinrichtungZeigen());
        var display = new ToolStripMenuItem("&Menü am Drucker …", null, (_, _) => MessageBox.Show(this,
            (_display?.Stand ?? "AshtaPrint ist noch nicht mit OctoPrint verbunden.") +
            "\n\nMit einer passenden Firmware gibt es am Drucker das Menü „AshtaPrint“: alles ausschalten, den Druck bewerten und ein Foto ins Tagebuch legen.",
            Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information));
        var ashtaCam = new ToolStripMenuItem("&AshtaCam installieren …", null, (_, _) => AshtaCamEinrichten());
        m.Items.Add(new ToolStripMenuItem("&Hilfe", null, einrichtung, ashtaCam, fehler, display, new ToolStripSeparator(), ueber));
        return m;
    }

    private Control BaueDrucken()
    {
        static FlowLayoutPanel Zeile(params Control[] c)
        {
            var z = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            foreach (var x in c) { x.Anchor = AnchorStyles.Left; z.Controls.Add(x); }
            return z;
        }
        static Label Text(string t) => new() { Text = t, AutoSize = true };

        _befunde.Columns.Add("Ergebnis", 110);
        _befunde.Columns.Add("Prüfung", 360);
        _befunde.Columns.Add("So änderst du es in Cura", 440);
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8 };
        for (int i = 0; i < 6; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
        t.Controls.Add(Zeile(Text("OctoPrint-Adresse:"), _adresse, _verbinden, _erklaeren), 0, 0);
        t.Controls.Add(_status, 0, 1);
        t.Controls.Add(Zeile(Text("Drucker:"), _drucker, _eigener, Text("Filament:"), _filament), 0, 2);
        t.Controls.Add(Zeile(_vomPc, _vomPi, _startcheck, _ausschalten), 0, 3);
        t.Controls.Add(_dateiKopf, 0, 4);
        t.Controls.Add(Zeile(_hochladen, _drucken, _hochStand), 0, 5);
        t.Controls.Add(_befunde, 0, 6);
        t.Controls.Add(_erklaerung, 0, 7);
        return t;
    }

    private async Task StartAsync()
    {
        try { _e = Einstellungen.Laden(); }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _speichernErlaubt = false;
            Fehler("Die Einstellungen ließen sich nicht lesen. Es gelten die Vorgaben, und die Datei bleibt unverändert.", ex);
        }
        try { _tagebuch.Laden(); }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        { Fehler("Das Tagebuch ließ sich nicht lesen. Die Datei bleibt unverändert, neue Einträge gehen deshalb gerade nicht.\n" + _tagebuch.Ordner, ex); }
        _tagebuchSeite.Fuellen();
        _adresse.Text = _e.Adresse;
        foreach (var f in _e.Filamente) _filament.Items.Add(f);
        ZeigeDrucker();
        _filament.SelectedIndex = Math.Max(0, _e.Filamente.FindIndex(f => f.Name == _e.LetztesFilament));
        _geladen = true;
        _kameras.AshtaCamPruefen();

        _ = Einzelstart.HorchenAsync(p => { try { BeginInvoke(() => VonAussen(p)); } catch (InvalidOperationException) { /* Fenster ist schon zu */ } }, _ende.Token);
        if (_startDatei is not null) VonAussen(_startDatei);

        // Kommt die erste Datei gerade aus Cura, soll nichts davor stehen.
        else if (!_e.EinrichtungAusgeblendet && EinrichtungDialog.Noetig(_e.Schluessel() is not null)) BeginInvoke(EinrichtungZeigen);

        // Beides zugleich: Die Statusabfrage wartet bis zu 15 Sekunden, so lange soll die Ansicht nicht stillstehen.
        var status = Task.CompletedTask;
        if (_e.Schluessel() is { } s) status = NutzeAsync(_e.Adresse, s);
        else _status.Text = "Nicht verbunden. „Verbinden“ öffnet eine Bestätigung im Browser.";
        await WebAsync(_e.Adresse);
        await status;
    }

    private void EinrichtungZeigen()
    {
        // Eine eben eingetippte Adresse zählt schon, auch wenn sie noch nicht verbunden ist.
        var adresse = _adresse.Text.Trim() is { Length: > 0 } a ? a : _e.Adresse;
        bool verbinden;
        using (var d = new EinrichtungDialog(adresse, adresse == _e.Adresse && _e.Schluessel() is not null, _e.EinrichtungAusgeblendet, ImBrowserOeffnen))
        {
            d.ShowDialog(this);
            verbinden = d.Verbinden;
            if (d.NichtMehrZeigen != _e.EinrichtungAusgeblendet) { _e.EinrichtungAusgeblendet = d.NichtMehrZeigen; Speichern(); }
        }
        if (!verbinden) return;
        _tabs.SelectedTab = _tabDrucken;
        _adresse.Text = adresse;
        _verbinden.PerformClick();
    }

    /// <summary>Ein weiterer Start von AshtaPrint, meist aus Cura: Fenster nach vorn, Datei prüfen.</summary>
    private async void VonAussen(string? datei)
    {
        if (IsDisposed) return;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        if (datei is null) return;
        _tabs.SelectedTab = _tabDrucken;
        await PruefePcAsync(datei);
    }

    private void HochladenZeigen()
    {
        bool geht = _pcDatei is not null && _client is not null && !_laedtHoch;
        _hochladen.Text = _aufPi is null ? "Hochladen" : "Hochgeladen";
        _drucken.Text = _aufPi is null ? "Hochladen und drucken …" : "Drucken …";
        _hochladen.Enabled = geht && _letzter is not null && _aufPi is null;
        _drucken.Enabled = geht && _letzter is { Zustand: "Operational" } && _ausschaltLauf is not { IsDisposed: false, Laeuft: true };
    }

    private async Task HochladenAsync(bool drucken)
    {
        if (_pcDatei is not { } datei || _client is not { } c || _info is not { } info || _laedtHoch) return;
        var name = Path.GetFileName(datei.Pfad);
        if (drucken)
        {
            int warnungen = Regeln.Pruefen(info, Kontext().Filament, _e.Drucker).Count(b => b.Stufe == Stufe.Warnung);
            var text = $"„{name}“ {(_aufPi is null ? "hochladen und sofort" : "jetzt")} drucken?\n\n" +
                       (warnungen > 0 ? $"⚠ Die Prüfung hat {(warnungen == 1 ? "eine Warnung" : warnungen + " Warnungen")} ergeben.\n\n" : "") +
                       $"• Ist das Druckbett leer und sauber?\n• Ist {Kontext().Filament.Name} eingelegt und reicht es ({info.FilamentMeter?.ToString("0.0") ?? "?"} m)?\n• Bleibt jemand in der Nähe, bis die erste Schicht liegt?";
            if (MessageBox.Show(this, text, Program.Titel, MessageBoxButtons.YesNo, warnungen > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        }
        // Während der Rückfrage kann aus Cura schon die nächste Datei gekommen sein. Gefragt wurde nach dieser hier.
        if (datei != _pcDatei || c != _client) { _hochStand.Text = "Inzwischen hat sich die Auswahl geändert. Bitte noch einmal."; return; }
        _laedtHoch = true;
        HochladenZeigen();
        _hochStand.Text = _aufPi is null ? "Lade hoch …" : "Starte den Druck …";
        try
        {
            if (drucken && _aufPi is { } da)
            {
                await c.DruckenAsync(da, _ende.Token);
                if (IsDisposed) return;
                _hochStand.Text = "Der Druck startet.";
                NachDruckstart();
                return;
            }

            // Solange sie offen ist, kann kein anderes Programm sie ändern. Hochgeladen wird genau, was geprüft wurde.
            await using var s = new FileStream(datei.Pfad, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
            if (s.Length != datei.Laenge || File.GetLastWriteTimeUtc(datei.Pfad) != datei.Geaendert)
                throw new InvalidOperationException("Die Datei hat sich seit der Prüfung geändert. Bitte prüfe sie noch einmal.");

            bool ueberschreiben = false;
            try { ueberschreiben = await c.GibtEsSchonAsync(name, _ende.Token); }
            catch (UnauthorizedAccessException) { /* Ohne Recht auf die Liste sagt OctoPrint es beim Hochladen. */ }
            if (IsDisposed) return;
            if (ueberschreiben && MessageBox.Show(this, $"Auf dem Pi liegt schon „{name}“. Überschreiben?\n\nOctoPrint vergisst dabei, wie oft die alte Datei gedruckt wurde.",
                Program.Titel, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) { _hochStand.Text = "Nicht hochgeladen."; return; }

            var fertig = await c.HochladenAsync(name, s, drucken, ueberschreiben, _ende.Token);
            PiStand? stand = null;
            try { stand = await c.StandAsync(fertig.Name, _ende.Token); }
            catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or System.Text.Json.JsonException || (ex is OperationCanceledException && !_ende.IsCancellationRequested))
            { /* Dann bleibt es bei „Hochladen“. */ }
            if (IsDisposed) return;
            if (datei == _pcDatei && c == _client && stand?.Groesse == datei.Laenge) _aufPi = stand;
            _hochStand.Text = (datei == _pcDatei ? "" : $"„{name}“: ") + (fertig.DruckGestartet ? "Hochgeladen, der Druck startet." : "Hochgeladen, liegt jetzt in OctoPrint.");
            if (fertig.DruckGestartet) NachDruckstart();
            else if (drucken)
                MessageBox.Show(this, "Die Datei liegt in OctoPrint, der Druck wurde aber nicht gestartet. Entweder ist der Drucker nicht bereit, " +
                    "oder dem Benutzer von AshtaPrint fehlt in OctoPrint das Recht „Print“ (Drucken).", Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            bool nurDruck = _aufPi is not null;
            if (ex is DateiVeraendert) _aufPi = null;
            _hochStand.Text = nurDruck ? "Druckstart nicht bestätigt." : "Nicht hochgeladen.";
            Fehler(nurDruck ? "Beim Starten des Drucks gab es ein Problem." : "Das Hochladen hat nicht geklappt.", ex);
        }
        finally
        {
            _laedtHoch = false;
            if (!IsDisposed) { HochladenZeigen(); _ = StatusAsync(); }
        }

        // Dort lässt sich der Druck verfolgen und anhalten. Kam inzwischen die nächste Datei, bleibt deren Ergebnis stehen.
        void NachDruckstart() { if (datei == _pcDatei) _tabs.SelectedTab = _tabWeb; }
    }

    // Ein „&“ im Namen wäre sonst ein Tastenkürzel.
    private void ZeigeDrucker() => _drucker.Text = _e.Drucker.Name.Replace("&", "&&") + " …";

    private void DruckerWaehlen()
    {
        using var d = new DruckerAuswahl(_e.Drucker, _e.EigenerDrucker);
        if (d.ShowDialog(this) != DialogResult.OK || d.Ergebnis == _e.Drucker) return;
        _e.Drucker = d.Ergebnis;
        Speichern();
        ZeigeDrucker();
        DruckerGeaendert();
    }

    private void EigenerDrucker()
    {
        using var d = new DruckerDialog(_e.EigenerDrucker ?? _e.Drucker with { Name = "Mein Drucker" });
        if (d.ShowDialog(this) != DialogResult.OK) return;
        _e.EigenerDrucker = _e.Drucker = d.Ergebnis;
        Speichern();
        ZeigeDrucker();
        DruckerGeaendert();
    }

    private void DruckerGeaendert()
    {
        if (_info is not null) ZeigeBefunde();
        _ki.Aktualisieren();
    }

    private DruckKontext Kontext() => new(_filament.SelectedItem as Filament ?? _e.Filamente[0], _e.Drucker, _info, _infoName, _client);

    private async Task StartcheckAsync()
    {
        _startcheck.Enabled = false;
        try
        {
            // Ohne geprüfte Datei die nehmen, die in OctoPrint schon ausgewählt ist.
            if (_info is null && _vomPi.Enabled) await PruefePiAsync();
            if (IsDisposed) return;
            using var d = new StartcheckDialog(Kontext(), _e.SpuleGramm, _letzter?.Datei, _tagebuch);
            d.ShowDialog(this);
            if (d.SpuleGramm != _e.SpuleGramm) { _e.SpuleGramm = d.SpuleGramm; Speichern(); }
        }
        finally { if (!IsDisposed) _startcheck.Enabled = true; }
    }

    private bool WartetAufAusschalten() => _nachDruckAus || _ausschaltLauf is { IsDisposed: false, Laeuft: true };

    private void Ausschalten()
    {
        if (_client is null) return;
        if (_ausschaltLauf is { IsDisposed: false } offen) { offen.Activate(); return; }
        using var d = new AusschaltenDialog(_e.Steckdosen, Druckende.KannBeobachtetWerden(_letzter), _nachDruckAus, async (s, ct) =>
        {
            var (ablauf, shelly) = await AblaufAsync(s, ct);
            using (shelly) await ablauf.VorpruefenAsync(ct);
        });
        // Endet der Druck, während der Dialog offen ist, geht es erst nach dem Schließen weiter.
        _ausschaltDialog = true;
        try { d.ShowDialog(this); }
        finally { _ausschaltDialog = false; }
        if (d.Ergebnis != _e.Steckdosen) { _e.Steckdosen = d.Ergebnis; Speichern(); }
        NachDruckAus(d.NachDruck && !d.Jetzt);
        if (d.Jetzt) AusschaltenStarten(nachDruck: false);
    }

    private void NachDruckAus(bool an)
    {
        _nachDruckAus = an;
        _ausschalten.Text = an ? "Schaltet nach dem Druck aus …" : "Alles ausschalten …";
        Wachhalten.Setze(an);
    }

    private void AusschaltenStarten(bool nachDruck, bool vomDisplay = false)
    {
        // Nach einem Druck muss die Temperatur bekannt sein. Von Hand entscheidet der Mensch.
        bool ohneDrucker = !nachDruck && !vomDisplay && _letzter is { Duese: null };
        if (ohneDrucker && MessageBox.Show(this, "OctoPrint ist nicht mit dem Drucker verbunden, die Temperatur der Düse ist deshalb unbekannt. Ist der Drucker sicher kalt?",
            Program.Titel, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        Wachhalten.Setze(true);
        _ausschaltLauf = new AusschaltenFenster(ct => AblaufAsync(_e.Steckdosen, ct), nachDruck, ohneDrucker, _ende.Token);
        _ausschaltLauf.Beendet += HochladenZeigen;
        HochladenZeigen();
        _ausschaltLauf.Beendet += () => Wachhalten.Setze(_nachDruckAus);
        _ausschaltLauf.StartPosition = FormStartPosition.Manual;   // CenterParent wirkt nur bei ShowDialog
        _ausschaltLauf.Location = new Point(Left + (Width - _ausschaltLauf.Width) / 2, Top + (Height - _ausschaltLauf.Height) / 2);
        _ausschaltLauf.Show(this);
    }

    private async Task<(Ausschalter Ablauf, IDisposable? Shelly)> AblaufAsync(SteckdosenEinstellung s, CancellationToken ct)
    {
        var pi = _client ?? throw new InvalidOperationException("AshtaPrint ist nicht mit OctoPrint verbunden.");
        var lebt = await Ausschalter.LebenszeichenAsync(pi.Basis, ct);
        if (!s.Schaltet) return (new Ausschalter(pi, null, "", [], lebt), null);
        var passwort = Einstellungen.ShellyOeffnen(s.PasswortGeschuetzt)
            ?? throw new InvalidOperationException("Das Passwort der Shelly lässt sich nicht lesen. Trag es bitte neu ein.");
        var shelly = new Shelly(s.Adresse, passwort);
        return (new Ausschalter(pi, shelly, s.Kennung, s.Nummern, lebt), shelly);
    }

    /// <summary>Bei jeder Statusabfrage, solange der Haken „Nach dem laufenden Druck“ gesetzt ist.</summary>
    private void DruckendePruefen(DruckStatus s)
    {
        if (!_nachDruckAus || _ausschaltDialog || Druckende.Von(s) is var lage && lage == Druckende.Lage.Laeuft) return;
        NachDruckAus(false);
        // Erst nach der Statusabfrage, damit ein offenes Fenster sie nicht aufhält.
        if (lage == Druckende.Lage.Fertig) BeginInvoke(() => AusschaltenStarten(nachDruck: true));
        else BeginInvoke(() => MessageBox.Show(this, "Der Druck ist nicht normal zu Ende gegangen. AshtaPrint hat deshalb nichts ausgeschaltet.",
            Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Information));
    }

    private void FehlerErklaeren()
    {
        using var d = new FehlerDialog(_client, _letzter?.Fehler, _ende.Token);
        d.ShowDialog(this);
    }

    private async Task WebAsync(string adresse)
    {
        int suche = ++_webSuche;
        _seiteDa = _navigiert = false;
        _startbild.Zeige(SucheText);
        try
        {
            _webBasis = OctoPrintClient.BasisAdresse(adresse);
            // Die Suche wartet nicht auf den Start der Webansicht, der selbst einige Sekunden dauern kann.
            _ = SucheAsync(suche);
            if (_web.CoreWebView2 is null)
            {
                await _web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(
                    userDataFolder: Path.Combine(Einstellungen.Ordner, "WebView2")));
                NurOctoPrintAnzeigen(_web.CoreWebView2!);
                _webBereit = true;
            }
            if (suche == _webSuche && !_navigiert) WebErneut();
        }
        catch (Exception ex) when (!IsDisposed)
        {
            _webSuche++;   // beendet die Suche
            _startbild.Zeige("Die OctoPrint-Ansicht ließ sich nicht starten", "Der Tab „Drucken“ geht trotzdem.\n\n" + Klartext.Fuer(ex));
        }
        catch { /* Fenster wurde während des Starts geschlossen */ }
    }

    /// <summary>
    /// Der Tab zeigt nur das eigene OctoPrint, deshalb prüft SmartScreen hier keine Adressen bei Microsoft.
    /// Links nach außen und neue Fenster gehen in den normalen Browser, der seinen eigenen Schutz hat.
    /// Ein weiteres WebView2-Fenster ohne diese Einstellung würde SmartScreen für den ganzen Datenordner wieder einschalten.
    /// </summary>
    private void NurOctoPrintAnzeigen(CoreWebView2 web)
    {
        web.Settings.IsReputationCheckingRequired = false;
        web.Settings.IsStatusBarEnabled = false;   // sonst steht "javascript:void(0)" unten links, auch noch in anderen Tabs
        web.NewWindowRequested += (_, e) => { e.Handled = true; ImBrowserOeffnen(e.Uri); };
        web.NavigationCompleted += (_, e) => SeiteFertig(e);
        web.NavigationStarting += (_, e) =>
        {
            _webNavigation = e.NavigationId;
            // Weiterleitungen bleiben im Tab, zum Beispiel zu einer vorgeschalteten Anmeldung.
            if (!e.IsUserInitiated || e.IsRedirected || _webBasis is null || !OctoPrintClient.FuehrtNachAussen(_webBasis, e.Uri)) return;
            e.Cancel = true;
            ImBrowserOeffnen(e.Uri);
        };
    }

    private void SeiteFertig(CoreWebView2NavigationCompletedEventArgs e)
    {
        if (IsDisposed || e.NavigationId != _webNavigation) return;   // von einer neueren Navigation überholt
        // Auf dem Pi antwortet oft ein vorgeschalteter Webserver mit 502 oder 503, solange OctoPrint selbst nicht läuft.
        bool keinKontakt = e.HttpStatusCode >= 500 || (e.HttpStatusCode == 0 && e.WebErrorStatus is
            CoreWebView2WebErrorStatus.CannotConnect or CoreWebView2WebErrorStatus.HostNameNotResolved or
            CoreWebView2WebErrorStatus.ServerUnreachable or CoreWebView2WebErrorStatus.Timeout or
            CoreWebView2WebErrorStatus.Disconnected or CoreWebView2WebErrorStatus.ConnectionReset);
        if (e.IsSuccess || (!keinKontakt && e.HttpStatusCode > 0))
        {
            _seiteDa = true;
            _startbild.Visible = false;
            return;
        }
        // Downloads und Links nach außen enden ebenfalls ohne Erfolg. Die Seite davor steht dann noch da.
        if (_seiteDa && !keinKontakt) return;

        _navigiert = false;
        KeinKontakt();
        if (!_seiteDa) return;   // Die Suche läuft schon.
        _seiteDa = false;
        _ = SucheAsync(++_webSuche);
    }

    private void KeinKontakt() => _startbild.Zeige("Kein Kontakt zu OctoPrint",
        $"Ist OctoPrint gestartet? Gesucht wird unter {_webBasis}\nAshtaPrint versucht es alle paar Sekunden erneut. Die Adresse änderst du im Tab „Drucken“.", knopf: true);

    /// <summary>
    /// Prüft den Anschluss selbst, weil der Browser erst nach vielen Sekunden aufgibt. Antwortet der Rechner,
    /// lässt sich Zeit nur noch die Seite, dann wird nicht abgebrochen: Ein langsamer Pi gilt nicht als weg.
    /// </summary>
    private async Task SucheAsync(int suche)
    {
        bool warWeg = false, ersteRunde = true;
        try
        {
            while (_webBasis is { } basis)
            {
                bool da = await OctoPrintClient.ErreichbarAsync(basis, TimeSpan.FromSeconds(2.5), _ende.Token);
                if (IsDisposed || _seiteDa || suche != _webSuche) return;
                if (!da)
                {
                    warWeg = true;
                    KeinKontakt();
                    // Braucht nur die Namenssuche zu lange, kann der Browser trotzdem ans Ziel kommen.
                    if (!_navigiert) WebErneut();
                }
                else if (warWeg || !_navigiert)
                {
                    warWeg = false;
                    WebErneut();
                }
                else if (!ersteRunde) _startbild.Zeige("Warte auf OctoPrint …", "Der Rechner antwortet, die Seite ist aber noch nicht da. Vielleicht startet OctoPrint gerade.");
                ersteRunde = false;
                await Task.Delay(2500, _ende.Token);
                if (IsDisposed || _seiteDa || suche != _webSuche) return;
            }
        }
        catch (OperationCanceledException) { /* Fenster wird geschlossen */ }
    }

    private void JetztVersuchen()
    {
        _startbild.Zeige(SucheText);
        WebErneut();
        _ = SucheAsync(++_webSuche);
    }

    private void WebErneut()
    {
        if (_webBasis is null || !_webBereit) return;
        _navigiert = true;
        _web.CoreWebView2!.Navigate(_webBasis.ToString());
    }

    private void ImBrowserOeffnen(string adresse)
    {
        // Nur Webadressen: Eine Seite soll über Windows keine anderen Programme starten können.
        if (!Uri.TryCreate(adresse, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return;
        try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception ex) { _status.Text = "Der Browser ließ sich nicht öffnen: " + Klartext.Fuer(ex); }
    }

    private async Task VerbindenAsync()
    {
        _verbinden.Enabled = false;
        try
        {
            var adresse = _adresse.Text.Trim();
            using var c = new OctoPrintClient(adresse);
            _status.Text = "Frage bei OctoPrint an …";
            if (!await c.KannAnfragenAsync(_ende.Token))
                throw new InvalidOperationException("Unter dieser Adresse antwortet kein OctoPrint mit Anwendungsschlüsseln.");
            var a = await c.SchluesselAnfragenAsync(_ende.Token);
            _status.Text = "Bitte in OctoPrint bestätigen.";
            if (a.BestaetigungsSeite is { } seite)
                Process.Start(new ProcessStartInfo(seite) { UseShellExecute = true });
            else
                _status.Text += " Die Anfrage erscheint in der OctoPrint-Oberfläche.";
            var schluessel = await c.AufSchluesselWartenAsync(a, _ende.Token);
            if (schluessel is null) { _status.Text = "Nicht verbunden. Die Anfrage wurde abgelehnt oder ist abgelaufen."; return; }

            _e.Adresse = adresse;
            _e.SetzeSchluessel(schluessel);
            Speichern();
            await NutzeAsync(adresse, schluessel);
            await WebAsync(adresse);
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { }
        catch (Exception ex) { _status.Text = "Verbindung fehlgeschlagen: " + Klartext.Fuer(ex); }
        finally { if (!IsDisposed) _verbinden.Enabled = true; }
    }

    private async Task NutzeAsync(string adresse, string schluessel)
    {
        _takt.Stop();
        try
        {
            var neu = new OctoPrintClient(adresse, schluessel);
            _client?.Dispose();
            _client = neu;
            _aufPi = null;
            _ausschalten.Enabled = true;
            DisplayVerbinden(neu);
        }
        catch (ArgumentException ex) { _status.Text = Klartext.Fuer(ex); return; }
        _takt.Start();
        await StatusAsync();
    }

    private void DisplayVerbinden(OctoPrintClient c)
    {
        _displayEnde?.Cancel();
        var ende = _displayEnde = CancellationTokenSource.CreateLinkedTokenSource(_ende.Token);
        var display = _display = new Druckerdisplay(c);
        display.Gewaehlt += b => { if (!IsDisposed && display == _display) _ = _displayMenue.AusfuehrenAsync(b, display); };
        _ = display.LaufenAsync(ende.Token);
    }

    /// <summary>„Alles ausschalten“ am Drucker. Die Rückfrage kam schon dort.</summary>
    /// <returns>Kurze Antwort für das Display.</returns>
    private async Task<string> VomDisplayAusschalten()
    {
        if (_client is not { } c || _ausschaltDialog) return "AshtaPrint ist belegt";
        if (_ausschaltLauf is { IsDisposed: false, Laeuft: true }) return "Laeuft schon";
        if (_laedtHoch) return "AshtaPrint ist belegt";
        if (!(await c.LageAsync(_ende.Token)).Bereit) return "Erst nach dem Druck";
        if (IsDisposed || c != _client || _laedtHoch || _ausschaltDialog || _ausschaltLauf is { IsDisposed: false, Laeuft: true }) return "AshtaPrint ist belegt";
        if (_ausschaltLauf is { IsDisposed: false } fertig) fertig.Close();
        NachDruckAus(false);
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        AusschaltenStarten(nachDruck: false, vomDisplay: true);
        return "Schalte alles aus";
    }

    private async Task StatusAsync()
    {
        if (_client is not { } c || _fragtGerade) return;
        _fragtGerade = true;
        try
        {
            var s = await c.StatusAsync(_ende.Token);
            if (IsDisposed || c != _client) return;
            _letzter = s;
            var rest = _restzeit.Schaetzen(c, s, _ende.Token);
            static string Grad(double? ist, double? soll) => ist is null ? "–" : $"{ist:0} / {soll ?? 0:0} °C";
            var text = $"{s.ZustandDeutsch}   |   Düse {Grad(s.Duese, s.DueseSoll)}   |   Bett {Grad(s.Bett, s.BettSoll)}";
            // Eigene Zeile mit Beschriftung, sonst wirkt die Restzeit wie eine Angabe zur geprüften Datei darunter.
            if (s.Datei is not null) text += (s.Zustand is "Starting" or "Printing" or "Pausing" or "Paused" or "Resuming" or "Finishing" or "Cancelling" ? "\nLäuft gerade: " : "\nIn OctoPrint gewählt: ") + s.Datei;
            if (s.Prozent is > 0 and < 100) text += $"   |   {s.Prozent:0} %{Restzeit.Text(rest, s.Zustand == "Printing", DateTime.Now)}";
            if (!string.IsNullOrEmpty(s.Fehler)) text += $"\nFehler: {Fehlerhilfe.Finde(s.Fehler)?.Titel ?? $"Drucker oder OctoPrint meldet „{s.Fehler}“"}\n„Fehler erklären“ sagt dir, was das bedeutet.";
            _status.Text = text;
            _vomPi.Enabled = s.DateiPfad is not null && s.DateiOrt == "local";
            HochladenZeigen();
            _displayMenue.Status(s);
            if (_display is { } d) _ = d.RestzeitAsync(s.Prozent, _restzeit.FuersDisplay, s.Zustand == "Printing", _ende.Token);
            DruckendePruefen(s);
        }
        catch (Exception ex)
        {
            if (IsDisposed || c != _client) return;
            _letzter = null;
            _vomPi.Enabled = false;
            HochladenZeigen();
            _status.Text = Klartext.Fuer(ex) + (Klartext.IstVoruebergehend(ex) ? " AshtaPrint versucht es weiter." : "");
        }
        finally { _fragtGerade = false; }
    }

    private Task PruefePcAsync(string pfad) => PruefeAsync(Path.GetFileName(pfad), async ct =>
    {
        await using var s = File.OpenRead(pfad);
        var stand = new PcDatei(pfad, s.Length, File.GetLastWriteTimeUtc(pfad));
        return (await GcodeInfo.LesenAsync(s, ct), stand);
    });

    private Task PruefePiAsync() => _client is { } c && _letzter is { DateiOrt: { } ort, DateiPfad: { } pfad } s
        ? PruefeAsync(s.Datei ?? pfad, async ct => (await c.DateiLesenAsync(ort, pfad, ct), null))
        : Task.CompletedTask;

    private async Task PruefeAsync(string name, Func<CancellationToken, Task<(GcodeInfo Info, PcDatei? Pc)>> lesen)
    {
        int lauf = ++_pruefLauf;
        _vomPc.Enabled = false;
        UseWaitCursor = true;
        try
        {
            // Im Hintergrund, damit das Fenster bei großen Dateien bedienbar bleibt.
            var (info, pc) = await Task.Run(() => lesen(_ende.Token));
            if (IsDisposed || lauf != _pruefLauf) return;   // inzwischen kam eine neuere Datei
            _info = info;
            _pcDatei = pc;
            _aufPi = null;
            _hochStand.Text = "";
            HochladenZeigen();
            _infoName = name;
            ZeigeBefunde();
            _ki.Aktualisieren();
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested) { }
        catch (Exception ex) { Fehler("Die Datei ließ sich nicht prüfen.", ex); }
        finally { if (!IsDisposed) { _vomPc.Enabled = true; UseWaitCursor = false; } }
    }

    private void ZeigeBefunde()
    {
        if (_info is not { } g || _filament.SelectedItem is not Filament f) return;
        _dateiKopf.Text = $"Geprüfte Datei: {_infoName}   |   Druckzeit {Regeln.Zeit(g.Druckzeit)}, {g.FilamentMeter?.ToString("0.0") ?? "?"} m Filament, " +
                          $"Schichthöhe {g.Schichthoehe?.ToString("0.##") ?? "?"} mm, {g.Schichten?.ToString() ?? "?"} Schichten";
        _befunde.BeginUpdate();
        _befunde.Items.Clear();
        bool englisch = Cura.Englisch();
        foreach (var b in Regeln.Pruefen(g, f, _e.Drucker))
            _befunde.Items.Add(new ListViewItem([b.Stufe switch { Stufe.Ok => "✓ OK", Stufe.Tipp => "★ Tipp", Stufe.Hinweis => "ℹ Hinweis", _ => "⚠ Warnung" }, b.Titel, b.Vorschlag?.Kurz(englisch) ?? ""]) { Tag = b });
        _befunde.EndUpdate();
        if (_befunde.Items.Count > 0) _befunde.Items[0].Selected = true;
    }

    private string Erklaerung(Befund b) =>
        (b.Vorschlag is { } v ? $"So geht es: {v.Satz(Cura.Englisch(), _info?.Slicer?.StartsWith("Cura", StringComparison.OrdinalIgnoreCase) != false)}\n" : "").ReplaceLineEndings() + b.Erklaerung;

    private static string? Gezogen(DragEventArgs a)
    {
        if (a.Data?.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } pfade) return null;
        return Einzelstart.IstDruckdatei(pfade[0]) ? pfade[0] : null;
    }

    private void Speichern()
    {
        if (!_speichernErlaubt) return;
        try { _e.Speichern(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Fehler("Die Einstellungen ließen sich nicht speichern.", ex); }
    }

    private void Beenden()
    {
        _takt.Stop();
        _tagebuchSeite.Sichern();
        _ende.Cancel();
        if (_filament.SelectedItem is Filament f && f.Name != _e.LetztesFilament) { _e.LetztesFilament = f.Name; Speichern(); }
        _client?.Dispose();
    }

    private void Fehler(string text, Exception ex) =>
        MessageBox.Show(this, text + "\n\n" + Klartext.Fuer(ex), Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
