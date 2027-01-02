using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using AshtaPrint.Kern;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace AshtaPrint;

/// <summary>
/// Reiter „AshtaCam“ im Tab „Kameras“: zeigt das eigenständige Programm AshtaCam, falls es auf diesem PC ist. AshtaPrint startet es ohne Fenster
/// („--plugin“), es nennt auf der Standardausgabe die Adresse seiner Oberfläche und endet, sobald seine Eingabe geschlossen wird.
/// Fehlt es noch, installiert der Reiter auf Klick das mitgelieferte.
/// </summary>
internal sealed class AshtaCamSeite : TabPage
{
    private readonly Label _text = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(16) };
    private readonly Button _erneut = new() { Text = "Erneut versuchen", AutoSize = true, Visible = false };
    private readonly CancellationTokenSource _zu;
    private Process? _p;
    private WebView2? _web;
    private Form? _fenster;
    private bool _gestartet, _richtetEin;
    private readonly Angebot _angebot = new() { Dock = DockStyle.Fill, Visible = false };
    private string? _paket;
    private int _lauf;   // ein neuer Start macht den vorigen ungültig

    /// <summary>„Nicht mehr anbieten“ wurde geklickt.</summary>
    public event Action? Abgelehnt;

    /// <summary>Fester Platz, an den AshtaPrint es legt. Kein Administrator nötig.</summary>
    private static readonly string Platz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "AshtaCam");

    public AshtaCamSeite(CancellationToken ende) : base("AshtaCam")
    {
        _zu = CancellationTokenSource.CreateLinkedTokenSource(ende);
        Controls.Add(_erneut);
        Controls.Add(_text);
        Controls.Add(_angebot);
        _angebot.Einrichten.Click += async (_, _) => { if (_paket is { } q) await EinrichtenAsync(q); };
        _angebot.Andere.Click += async (_, _) => { if (Waehlen() is { } q) await EinrichtenAsync(q); };
        _angebot.Nein.Click += async (_, _) =>
        {
            if (Finden() is null) { Abgelehnt?.Invoke(); return; }
            _angebot.Visible = false;
            if (!_gestartet) await BeginnenAsync();
        };
        _erneut.Click += async (_, _) => await StartenAsync();
        SizeChanged += (_, _) => _erneut.Location = new Point((Width - _erneut.Width) / 2, Math.Max(0, Height - _erneut.Height - 16));
    }

    /// <summary>Wo AshtaCam liegt, oder null. AshtaCam trägt sich bei jedem normalen Start selbst ein.</summary>
    public static string? Finden()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\AshtaCam");
            return k?.GetValue("Pfad") is string p && Path.IsPathFullyQualified(p) && File.Exists(p) ? p : null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { return null; }
    }

    // Erst starten, wenn jemand den Tab öffnet.
    protected override async void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible || IsDisposed || Disposing) return;
        if (_fenster is null && FindForm() is { } f)
        {
            _fenster = f;
            f.SizeChanged += (_, _) => Anhalten();
            // Inzwischen von Hand gestartet oder installiert: Dann ist es jetzt zu finden.
            f.Activated += async (_, _) => { if (Visible && !_gestartet) await BeginnenAsync(); };
        }
        if (!_gestartet) await BeginnenAsync();
    }

    private async Task BeginnenAsync()
    {
        if (_richtetEin) return;
        if (Finden() is null) { await AngebotZeigenAsync(); return; }
        _gestartet = true;
        _angebot.Visible = false;
        await StartenAsync();
    }

    /// <summary>Bietet das Einrichten an, auch wenn es schon eine ältere Fassung gibt.</summary>
    public async Task AngebotZeigenAsync()
    {
        _angebot.Visible = true;
        _angebot.BringToFront();
        var da = Finden();
        var (mit, jetzt, neu) = await Task.Run(() => { var m = Mitgeliefert(); return (m, Fassung(da), Fassung(m)); });
        if (IsDisposed || _richtetEin) return;
        _paket = da is null || AshtaCamPaket.Lohnt(jetzt, neu) ? mit : null;
        _angebot.Zeige(_paket is null ? null : neu, da is not null, jetzt);
    }

    private static string? Mitgeliefert() => AshtaCamPaket.Mitgeliefert(AppContext.BaseDirectory);

    private static Version? Fassung(string? pfad)
    {
        if (pfad is null) return null;
        try { var v = FileVersionInfo.GetVersionInfo(pfad); return v.FileVersion is null ? null : new(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart); }
        catch (IOException) { return null; }
    }

    private static string Lesbar(Version? v) => v?.ToString(3) ?? "unbekannter Version";

    /// <summary>Aus dem Setup von AshtaPrint: AshtaCam installieren, wenn es fehlt, oder erneuern, wenn das mitgelieferte neuer ist.</summary>
    public static void AusSetup()
    {
        if (Mitgeliefert() is not { } mit) return;
        var da = Finden();
        if (da is null || AshtaCamPaket.Lohnt(Fassung(da), Fassung(mit))) Installieren(mit);
    }

    private static void Installieren(string quelle)
    {
        var pfad = AshtaCamPaket.Einrichten(quelle, Platz, p => FileVersionInfo.GetVersionInfo(p).ProductName == "AshtaCam");
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\AshtaCam")) k.SetValue("Pfad", pfad);
        Startmenue(pfad);
    }

    private string? Waehlen()
    {
        using var d = new OpenFileDialog { Title = "AshtaCam auswählen", Filter = "AshtaCam (ZIP-Datei oder AshtaCam.exe)|AshtaCam*.zip;AshtaCam.exe|Alle ZIP-Dateien|*.zip" };
        return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
    }

    private async Task EinrichtenAsync(string quelle)
    {
        if (_richtetEin) return;
        _richtetEin = true;
        _lauf++;
        Aufraeumen();   // eine ältere Fassung darf beim Ersetzen nicht laufen
        _angebot.Visible = false;
        Zeige("AshtaCam wird installiert …", knopf: false);
        try
        {
            await Task.Run(() => Installieren(quelle));
            if (IsDisposed) return;
            _gestartet = true;
            await StartenAsync();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _gestartet = false;
            _ = AngebotZeigenAsync();
            MessageBox.Show(this, "AshtaCam ließ sich nicht installieren.\n\n" + Klartext.Fuer(ex), Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { _richtetEin = false; }
    }

    /// <summary>Damit es auch ohne AshtaPrint zu finden ist. Klappt das nicht, geht der Tab trotzdem.</summary>
    private static void Startmenue(string pfad)
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
            var l = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AshtaCam.lnk"));
            l.TargetPath = pfad;
            l.WorkingDirectory = Path.GetDirectoryName(pfad);
            l.Save();
        }
        catch (Exception ex) { Trace.TraceWarning(ex.ToString()); }
    }

    /// <summary>Bei minimiertem Fenster laufen keine Livebilder. Ein anderer Tab verdeckt die Webansicht von selbst.</summary>
    private void Anhalten()
    {
        if (_web is { IsDisposed: false } w) w.Visible = _fenster is not { WindowState: FormWindowState.Minimized };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_zu.IsCancellationRequested) _zu.Cancel();
        if (disposing) Aufraeumen();
        base.Dispose(disposing);
    }

    private void Aufraeumen()
    {
        _web?.Dispose();
        _web = null;
        var p = _p;
        _p = null;
        if (p is null) return;
        // Eingabe zu heißt: AshtaCam beendet sich. Hängt es, räumt Windows mit AshtaPrint auf.
        try { p.StandardInput.Close(); } catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
        p.Dispose();
    }

    private async Task StartenAsync()
    {
        var ct = _zu.Token;
        int lauf = ++_lauf;
        Aufraeumen();
        Zeige("AshtaCam startet …", knopf: false);
        try
        {
            var seite = await ProgrammAsync(ct);
            // Gleicher Ordner und gleiche Angaben wie im Tab „OctoPrint“, sonst verweigert WebView2 den Start.
            var umgebung = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Einstellungen.Ordner, "WebView2"));
            var art = umgebung.CreateCoreWebView2ControllerOptions();
            art.IsInPrivateModeEnabled = true;   // hinterlässt keinen Verlauf mit der Adresse samt Kennwort
            if (IsDisposed || ct.IsCancellationRequested || lauf != _lauf) return;
            var ansicht = _web = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(ansicht);
            ansicht.SendToBack();   // der Text verdeckt die Webansicht, bis sie etwas zeigt
            await ansicht.EnsureCoreWebView2Async(umgebung, art);
            if (IsDisposed || ct.IsCancellationRequested || _web != ansicht) return;
            Einschraenken(ansicht.CoreWebView2!, seite.AbsoluteUri);
            ansicht.CoreWebView2!.Navigate(seite.AbsoluteUri);
            _text.Visible = false;
            Anhalten();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsDisposed || ct.IsCancellationRequested || lauf != _lauf) return;
            Aufraeumen();
            Zeige("AshtaCam ließ sich nicht starten.\n\n" + Klartext.Fuer(ex));
        }
    }

    private async Task<Uri> ProgrammAsync(CancellationToken ct)
    {
        var pfad = Finden() ?? throw new InvalidOperationException("Das Programm ist nicht mehr da. Liegt es jetzt in einem anderen Ordner, starte es dort einmal von Hand.");
        var p = new Process
        {
            StartInfo = new(pfad, "--plugin") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true },
            EnableRaisingEvents = true,
        };
        p.Exited += (_, _) =>
        {
            try { BeginInvoke(() => { if (_p == p && _web is not null) { Aufraeumen(); Zeige("AshtaCam wurde unerwartet beendet."); } }); }
            catch (InvalidOperationException) { /* Tab ist gerade zu */ }
        };
        try { p.Start(); } catch (Win32Exception) { p.Dispose(); throw; }
        _p = p;
        Livebildserver.Absichern(p);
        string? zeile;
        // Beim ersten Mal prüft der Virenscanner das Programm, das kann dauern.
        try { zeile = await p.StandardOutput.ReadLineAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(60), ct); }
        catch (TimeoutException ex) { throw new InvalidOperationException("Es antwortet nicht.", ex); }
        try
        {
            using var j = JsonDocument.Parse(zeile ?? "");
            if (j.RootElement.TryGetProperty("fehler", out var f)) throw new InvalidOperationException(f.GetString());
            var seite = new Uri(j.RootElement.GetProperty("seite").GetString()!);
            return seite is { Scheme: "http", Host: "127.0.0.1" } ? seite : throw new FormatException();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or ArgumentNullException)
        { throw new InvalidOperationException("Diese Fassung von AshtaCam passt nicht zu AshtaPrint. Nimm von beiden die neueste.", ex); }
    }

    /// <summary>Die Webansicht zeigt nur AshtaCam. SmartScreen aus wie im Tab „OctoPrint“, sonst wäre es dort wieder an.</summary>
    private static void Einschraenken(CoreWebView2 web, string seite)
    {
        var s = web.Settings;
        s.IsReputationCheckingRequired = false;
        s.AreDevToolsEnabled = s.AreDefaultContextMenusEnabled = s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsStatusBarEnabled = s.AreHostObjectsAllowed = s.IsPasswordAutosaveEnabled = s.IsGeneralAutofillEnabled = false;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.NavigationStarting += (_, e) => e.Cancel = e.Uri != seite;
        web.PermissionRequested += (_, e) =>
        {
            // Für USB-Webcams, die man in AshtaCam selbst hinzugefügt hat.
            e.State = e.PermissionKind == CoreWebView2PermissionKind.Camera && seite.StartsWith(e.Uri, StringComparison.Ordinal) ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            e.SavesInProfile = false;
        };
    }

    private void Zeige(string text, bool knopf = true)
    {
        if (IsDisposed) return;
        _text.Text = text;
        _text.Visible = true;
        _erneut.Visible = knopf;
        if (_angebot.Visible) { _angebot.BringToFront(); return; }   // aus dem Menü geöffnet, während AshtaCam startet
        _text.BringToFront();
        _erneut.BringToFront();
    }

    /// <summary>Der Inhalt des Tabs, solange AshtaCam fehlt.</summary>
    private sealed class Angebot : Panel
    {
        private readonly Label _stand = new() { AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(3, 10, 3, 10), UseMnemonic = false };
        private readonly TableLayoutPanel _t = new() { AutoSize = true, ColumnCount = 1 };
        public Button Einrichten { get; } = new() { Text = "AshtaCam installieren", AutoSize = true };
        public Button Andere { get; } = new() { Text = "Andere Datei wählen …", AutoSize = true };
        public Button Nein { get; } = new() { Text = "Nicht mehr anbieten", AutoSize = true };

        public Angebot()
        {
            _t.Controls.Add(new Label { Text = "Kameras auch steuern", AutoSize = true, Font = new Font("Segoe UI", 15, FontStyle.Bold) });
            _t.Controls.Add(new Label { Text = "AshtaCam findet Netzwerkkameras und USB-Webcams selbst. Kameras mit yi-hack kannst du damit schalten und gemeinsam einrichten.", AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(3, 6, 3, 0) });
            _t.Controls.Add(_stand);
            var k = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
            k.Controls.AddRange([Einrichten, Andere, Nein]);
            _t.Controls.Add(k);
            Controls.Add(_t);
            Zeige(null, false, null);
        }

        /// <param name="neu">Fassung, die AshtaPrint mitbringt. Null, wenn keine beiliegt oder die vorhandene schon so neu ist.</param>
        public void Zeige(Version? neu, bool schonDa, Version? jetzt)
        {
            _stand.Text = (neu, schonDa) switch
            {
                (not null, false) => $"AshtaCam {Lesbar(neu)} liegt AshtaPrint bei. Ein Klick genügt, Internet und Administratorrechte sind dafür nicht nötig.",
                (not null, true) => $"Auf diesem PC ist AshtaCam {Lesbar(jetzt)}, AshtaPrint bringt {Lesbar(neu)} mit. Deine Kameraliste bleibt beim Erneuern erhalten.",
                (null, true) => $"AshtaCam {Lesbar(jetzt)} ist schon installiert. Eine neuere Fassung liegt AshtaPrint nicht bei.",
                _ => "Dieser Fassung von AshtaPrint liegt AshtaCam nicht bei. Hast du ein AshtaCam-Paket, kannst du es hier auswählen.",
            };
            Einrichten.Visible = neu is not null;
            Einrichten.Text = schonDa ? "AshtaCam erneuern" : "AshtaCam installieren";
            Nein.Text = schonDa ? "Zurück" : "Nicht mehr anbieten";
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            _t.Location = new Point(Math.Max(0, (Width - _t.Width) / 2), Math.Max(0, (Height - _t.Height) / 2));
        }
    }
}
