using System.Diagnostics;
using AshtaCam.Kern;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AshtaCam;

/// <summary>Nur ein Rahmen: Die ganze Oberfläche ist die Seite aus Kern/Ui.</summary>
internal sealed class Hauptfenster : Form
{
    private static readonly Color Hintergrund = Color.FromArgb(0xED, 0xF3, 0xF5);
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Hintergrund };
    private readonly RegisteredWaitHandle _warten;
    private Zentrale? _zentrale;
    private Server? _server;

    public Hauptfenster(EventWaitHandle zeigen)
    {
        Text = Program.Titel;
        using (var symbol = typeof(Hauptfenster).Assembly.GetManifestResourceStream("AshtaCam.ico")!) Icon = new Icon(symbol);
        Font = new Font("Segoe UI", 10);
        BackColor = Hintergrund;
        ClientSize = new Size(1280, 860);
        MinimumSize = new Size(620, 480);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(_web);
        Load += async (_, _) => await StartenAsync();
        // Minimiert laufen keine Livebilder.
        SizeChanged += (_, _) => _web.Visible = WindowState != FormWindowState.Minimized;
        _warten = ThreadPool.RegisterWaitForSingleObject(zeigen, (_, _) =>
        {
            try { BeginInvoke(NachVorn); } catch (InvalidOperationException) { /* Fenster ist noch nicht da oder gerade zu */ }
        }, null, Timeout.Infinite, executeOnlyOnce: false);
        FormClosed += (_, _) => Beenden();
    }

    private void NachVorn()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    private async Task StartenAsync()
    {
        try
        {
            _zentrale = Program.NeueZentrale();
            _server = await Server.StartenAsync(_zentrale, Program.Bilder);
            var umgebung = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Program.Ordner, "WebView2"));
            var art = umgebung.CreateCoreWebView2ControllerOptions();
            art.IsInPrivateModeEnabled = true;   // hinterlässt keinen Verlauf mit der Adresse samt Kennwort
            await _web.EnsureCoreWebView2Async(umgebung, art);
            var seite = _server.Seite.AbsoluteUri;
            var web = _web.CoreWebView2;
            var s = web.Settings;
            s.AreDevToolsEnabled = s.AreDefaultContextMenusEnabled = s.AreBrowserAcceleratorKeysEnabled = false;
            s.IsStatusBarEnabled = s.AreHostObjectsAllowed = s.IsReputationCheckingRequired = false;
            s.IsPasswordAutosaveEnabled = s.IsGeneralAutofillEnabled = false;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.NavigationStarting += (_, e) => e.Cancel = e.Uri != seite;
            web.PermissionRequested += (_, e) =>
            {
                // Für die USB-Webcams. Gefragt wird nicht, weil man sie selbst hinzugefügt hat.
                e.State = e.PermissionKind == CoreWebView2PermissionKind.Camera && seite.StartsWith(e.Uri, StringComparison.Ordinal) ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                e.SavesInProfile = false;
            };
            web.ProcessFailed += (_, e) => { if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited) web.Reload(); };
            web.Navigate(seite);
        }
        catch (Exception) when (IsDisposed || Disposing) { }
        catch (WebView2RuntimeNotFoundException)
        {
            if (MessageBox.Show(this, "AshtaCam braucht die „WebView2-Laufzeit“ von Microsoft. Sie fehlt auf diesem PC.\n\nDie Seite zum Herunterladen jetzt öffnen?", Program.Titel, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo("https://developer.microsoft.com/microsoft-edge/webview2/") { UseShellExecute = true })?.Dispose();
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "AshtaCam ließ sich nicht starten.\n\n" + ex.Message, Program.Titel, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    private void Beenden()
    {
        _warten.Unregister(null);
        var (s, z) = (_server, _zentrale);
        // Auf einem anderen Thread, sonst wartet das Fenster auf sich selbst. Dauert es zu lange, räumt Windows auf.
        Task.Run(async () =>
        {
            if (s is not null) await s.DisposeAsync();
            if (z is not null) await z.DisposeAsync();
        }).Wait(TimeSpan.FromSeconds(4));
    }
}
