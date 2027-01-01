using System.Text.Json;
using AshtaPrint.Kern;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AshtaPrint;

/// <summary>
/// Livebild einer Kamera, für das eigene Fenster und den Tab „Kameras“. Startet, sobald es zu sehen ist, und endet mit Dispose.
/// Drehung, Zuschnitt und verdeckte Bereiche gelten auch hier.
/// </summary>
internal sealed class LivebildAnsicht : Panel
{
    private readonly Label _text = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(16) };
    private readonly Button _erneut = new() { Text = "Erneut versuchen", AutoSize = true, Visible = false, ForeColor = SystemColors.ControlText, BackColor = SystemColors.Control };
    private readonly KameraEinstellung _kamera;
    private readonly Func<OctoPrintClient?> _pi;
    private readonly CancellationTokenSource _zu;
    private WebView2? _web;
    private Livebildserver? _server;
    private bool _gestartet;

    /// <summary>Doppelklick auf das Bild.</summary>
    public event Action? Doppelklick;

    public LivebildAnsicht(KameraEinstellung k, Func<OctoPrintClient?> pi, CancellationToken ende)
    {
        (_kamera, _pi, _zu) = (k, pi, CancellationTokenSource.CreateLinkedTokenSource(ende));
        BackColor = Color.FromArgb(40, 40, 40);
        ForeColor = Color.Gainsboro;
        Controls.Add(_text);
        Controls.Add(_erneut);
        _text.DoubleClick += (_, _) => Doppelklick?.Invoke();
        _erneut.Click += async (_, _) => await StartenAsync();
        SizeChanged += (_, _) => _erneut.Location = new Point((Width - _erneut.Width) / 2, Math.Max(0, Height - _erneut.Height - 16));
    }

    // Windows legt das Fensterelement erst an, wenn es gebraucht wird, also beim ersten Anzeigen.
    protected override async void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_gestartet) return;
        _gestartet = true;
        await StartenAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_zu.IsCancellationRequested) _zu.Cancel();
        if (disposing) Aufraeumen();
        base.Dispose(disposing);
    }

    private void Aufraeumen()
    {
        _server?.Dispose();
        _server = null;
        _web?.Dispose();
        _web = null;
    }

    private async Task StartenAsync()
    {
        var ct = _zu.Token;
        Aufraeumen();
        Zeige("Starte das Livebild …", knopf: false);
        try
        {
            var (quelle, wie) = await QuelleAsync(_pi(), ct);
            var server = await Livebildserver.StartenAsync(quelle, ct);
            if (IsDisposed || ct.IsCancellationRequested) { server.Dispose(); return; }
            _server = server;
            server.Ausgefallen += () =>
            {
                try { BeginInvoke(() => { if (_server == server) Zeige("Der Baustein für das Livebild wurde unerwartet beendet."); }); }
                catch (InvalidOperationException) { /* Ansicht ist gerade zu */ }
            };

            // Gleicher Ordner und gleiche Angaben wie im Tab „OctoPrint“, sonst verweigert WebView2 den Start.
            var umgebung = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Einstellungen.Ordner, "WebView2"));
            var art = umgebung.CreateCoreWebView2ControllerOptions();
            art.IsInPrivateModeEnabled = true;   // hinterlässt keinen Verlauf mit der Adresse samt Kennwort
            var ansicht = _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
            Controls.Add(ansicht);
            ansicht.SendToBack();   // der Text verdeckt die Webansicht, bis sie etwas zeigt
            await ansicht.EnsureCoreWebView2Async(umgebung, art);
            if (IsDisposed || ct.IsCancellationRequested) return;
            var web = ansicht.CoreWebView2!;
            Einschraenken(web, server.Seite);
            await web.AddScriptToExecuteOnDocumentCreatedAsync($"window.ashtaprint = {Angaben(wie)};");
            if (IsDisposed || ct.IsCancellationRequested) return;
            web.WebMessageReceived += (_, e) => { if (e.TryGetWebMessageAsString() == "doppelklick") Doppelklick?.Invoke(); };
            web.Navigate(server.Seite.AbsoluteUri);
            _text.Visible = false;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsDisposed || ct.IsCancellationRequested) return;
            Aufraeumen();
            Zeige($"Das Livebild von „{_kamera.Name}“ geht gerade nicht.\n\n{Klartext.Fuer(ex)}");
        }
    }

    private async Task<(string Quelle, Kamera? Wie)> QuelleAsync(OctoPrintClient? pi, CancellationToken ct)
    {
        Kamera? wie = null;
        if (_kamera.IstOctoPrint)
        {
            if (pi is null) throw new InvalidOperationException("Für die OctoPrint-Kamera erst im Tab „Assistent“ mit OctoPrint verbinden.");
            wie = await pi.KameraAsync(ct);
            if (_kamera.Livebild.Length == 0) return (Kameraabruf.LivebildMitZugang(await pi.LivebildFindenAsync(wie, ct), "", ""), wie);
        }
        var passwort = Einstellungen.PasswortOeffnen(_kamera.PasswortGeschuetzt)
            ?? throw new InvalidOperationException("Das Passwort der Kamera lässt sich nicht lesen. Trag es unter „Kameras …“ neu ein.");
        return (Kameraabruf.LivebildMitZugang(Kameraabruf.LivebildLesen(_kamera.Livebild), _kamera.Benutzer, passwort), wie);
    }

    /// <summary>Wie die Seite das Bild drehen und beschneiden soll, in derselben Reihenfolge wie bei Foto.cs.</summary>
    private string Angaben(Kamera? wie) => JsonSerializer.Serialize(new
    {
        spiegelnH = wie?.SpiegelnH ?? false,
        spiegelnV = wie?.SpiegelnV ?? false,
        viertel = ((wie?.Drehen90 == true ? 3 : 0) + _kamera.Drehung) & 3,
        zuschnitt = _kamera.Zuschnitt,
        verdeckt = _kamera.Verdeckt,
    });

    /// <summary>Die Webansicht zeigt nur die eigene Seite. SmartScreen aus wie im Tab „OctoPrint“, sonst wäre es dort wieder an.</summary>
    private static void Einschraenken(CoreWebView2 web, Uri seite)
    {
        var s = web.Settings;
        s.IsReputationCheckingRequired = false;
        s.AreDevToolsEnabled = s.AreDefaultContextMenusEnabled = s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsStatusBarEnabled = s.IsZoomControlEnabled = s.AreHostObjectsAllowed = false;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.NavigationStarting += (_, e) => e.Cancel = e.Uri != seite.AbsoluteUri;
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
