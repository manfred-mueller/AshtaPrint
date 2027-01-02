using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using AshtaPrint.Kern;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace AshtaPrint;

/// <summary>
/// Tab „AshtaCam“: zeigt das eigenständige Programm AshtaCam, falls es auf diesem PC ist. AshtaPrint startet es ohne Fenster
/// („--plugin“), es nennt auf der Standardausgabe die Adresse seiner Oberfläche und endet, sobald seine Eingabe geschlossen wird.
/// </summary>
internal sealed class AshtaCamSeite : TabPage
{
    private readonly Label _text = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(16) };
    private readonly Button _erneut = new() { Text = "Erneut versuchen", AutoSize = true, Visible = false };
    private readonly CancellationTokenSource _zu;
    private Process? _p;
    private WebView2? _web;
    private Form? _fenster;
    private bool _gestartet;

    public AshtaCamSeite(CancellationToken ende) : base("AshtaCam")
    {
        _zu = CancellationTokenSource.CreateLinkedTokenSource(ende);
        Controls.Add(_erneut);
        Controls.Add(_text);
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
        }
        if (_gestartet) return;
        _gestartet = true;
        await StartenAsync();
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
        Aufraeumen();
        Zeige("AshtaCam startet …", knopf: false);
        try
        {
            var seite = await ProgrammAsync(ct);
            // Gleicher Ordner und gleiche Angaben wie im Tab „OctoPrint“, sonst verweigert WebView2 den Start.
            var umgebung = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Einstellungen.Ordner, "WebView2"));
            var art = umgebung.CreateCoreWebView2ControllerOptions();
            art.IsInPrivateModeEnabled = true;   // hinterlässt keinen Verlauf mit der Adresse samt Kennwort
            if (IsDisposed || ct.IsCancellationRequested) return;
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
            if (IsDisposed || ct.IsCancellationRequested) return;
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
        _text.BringToFront();
        _erneut.BringToFront();
    }
}
