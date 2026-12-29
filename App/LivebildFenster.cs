using System.Text.Json;
using AshtaPrint.Kern;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AshtaPrint;

/// <summary>Eigenes Fenster mit dem Livebild einer Kamera. Drehung, Zuschnitt und verdeckte Bereiche gelten auch hier.</summary>
internal sealed class LivebildFenster : Form
{
    private static readonly List<LivebildFenster> Offene = [];

    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly Label _text = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Text = "Starte das Livebild …", Padding = new Padding(24) };
    private readonly KameraEinstellung _kamera;
    private readonly CancellationTokenSource _zu;
    private Livebildserver? _server;

    /// <summary>Öffnet das Fenster. Ist es für diese Kamera schon offen, kommt es nach vorn.</summary>
    public static void Oeffnen(KameraEinstellung k, Func<OctoPrintClient?> pi, CancellationToken ende)
    {
        if (Offene.Find(f => f._kamera.Id == k.Id) is { } da)
        {
            if (da._kamera == k && da._server is not null)
            {
                if (da.WindowState == FormWindowState.Minimized) da.WindowState = FormWindowState.Normal;
                da.Activate();
                return;
            }
            da.Close();   // Einstellungen geändert oder nicht zustande gekommen: neu öffnen
        }
        new LivebildFenster(k, pi, ende).Show();
    }

    private LivebildFenster(KameraEinstellung k, Func<OctoPrintClient?> pi, CancellationToken ende)
    {
        _kamera = k;
        _zu = CancellationTokenSource.CreateLinkedTokenSource(ende);
        Text = $"{k.Name} – Livebild";
        using (var symbol = typeof(LivebildFenster).Assembly.GetManifestResourceStream("AshtaPrint.ico")!) Icon = new Icon(symbol);
        Font = new Font("Segoe UI", 11);
        ClientSize = new Size(960, 540);
        MinimumSize = new Size(320, 240);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(40, 40, 40);
        ForeColor = Color.Gainsboro;
        _web.DefaultBackgroundColor = BackColor;
        Controls.Add(_web);
        Controls.Add(_text);
        _text.BringToFront();   // verdeckt die Webansicht, bis sie etwas zeigt
        Offene.Add(this);
        // Schließt das Hauptfenster, schließt auch dieses.
        var mit = ende.Register(() => { if (!IsDisposed) Close(); });
        FormClosed += (_, _) => { mit.Dispose(); Offene.Remove(this); _zu.Cancel(); _server?.Dispose(); };
        Shown += async (_, _) => await StartenAsync(pi());
    }

    private async Task StartenAsync(OctoPrintClient? pi)
    {
        var ct = _zu.Token;
        try
        {
            var (quelle, wie) = await QuelleAsync(pi, ct);
            var server = await Livebildserver.StartenAsync(quelle, ct);
            if (IsDisposed || ct.IsCancellationRequested) { server.Dispose(); return; }
            _server = server;
            server.Ausgefallen += () =>
            {
                try { BeginInvoke(() => Zeige("Der Baustein für das Livebild wurde unerwartet beendet.\nSchließ dieses Fenster und öffne das Livebild noch einmal.")); }
                catch (InvalidOperationException) { /* Fenster ist gerade zu */ }
            };

            // Gleicher Ordner und gleiche Angaben wie im Tab „OctoPrint“, sonst verweigert WebView2 den Start.
            var umgebung = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Einstellungen.Ordner, "WebView2"));
            var art = umgebung.CreateCoreWebView2ControllerOptions();
            art.IsInPrivateModeEnabled = true;   // hinterlässt keinen Verlauf mit der Adresse samt Kennwort
            await _web.EnsureCoreWebView2Async(umgebung, art);
            if (IsDisposed || ct.IsCancellationRequested) return;
            var web = _web.CoreWebView2!;
            Einschraenken(web, server.Seite);
            await web.AddScriptToExecuteOnDocumentCreatedAsync($"window.ashtaprint = {Angaben(wie)};");
            if (IsDisposed || ct.IsCancellationRequested) return;
            web.Navigate(server.Seite.AbsoluteUri);
            _text.Visible = false;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsDisposed || ct.IsCancellationRequested) return;
            _server?.Dispose();
            _server = null;
            Zeige($"Das Livebild von „{_kamera.Name}“ geht gerade nicht.\n\n{ex.Message}");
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

    /// <summary>Das Fenster zeigt nur die eigene Seite. SmartScreen aus wie im Tab „OctoPrint“, sonst wäre es dort wieder an.</summary>
    private static void Einschraenken(CoreWebView2 web, Uri seite)
    {
        var s = web.Settings;
        s.IsReputationCheckingRequired = false;
        s.AreDevToolsEnabled = s.AreDefaultContextMenusEnabled = s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsStatusBarEnabled = s.IsZoomControlEnabled = s.AreHostObjectsAllowed = s.IsWebMessageEnabled = false;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.NavigationStarting += (_, e) => e.Cancel = e.Uri != seite.AbsoluteUri;
    }

    private void Zeige(string text)
    {
        if (IsDisposed) return;
        _text.Text = text;
        _text.Visible = true;
        _text.BringToFront();
    }
}
