using AshtaPrint.Kern;

namespace AshtaPrint;

/// <summary>Eigenes Fenster mit dem Livebild einer Kamera.</summary>
internal sealed class LivebildFenster : Form
{
    private static readonly List<LivebildFenster> Offene = [];
    private readonly KameraEinstellung _kamera;

    /// <summary>Öffnet das Fenster. Ist es für diese Kamera schon offen, kommt es nach vorn.</summary>
    public static void Oeffnen(KameraEinstellung k, Func<OctoPrintClient?> pi, CancellationToken ende)
    {
        if (Offene.Find(f => f._kamera.Id == k.Id) is { } da)
        {
            if (da._kamera == k)
            {
                if (da.WindowState == FormWindowState.Minimized) da.WindowState = FormWindowState.Normal;
                da.Activate();
                return;
            }
            da.Close();   // Einstellungen geändert: neu öffnen
        }
        new LivebildFenster(k, pi, ende).Show();
    }

    private LivebildFenster(KameraEinstellung k, Func<OctoPrintClient?> pi, CancellationToken ende)
    {
        _kamera = k;
        Text = $"{k.Name} – Livebild";
        using (var symbol = typeof(LivebildFenster).Assembly.GetManifestResourceStream("AshtaPrint.ico")!) Icon = new Icon(symbol);
        Font = new Font("Segoe UI", 11);
        ClientSize = new Size(960, 540);
        MinimumSize = new Size(320, 240);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(new LivebildAnsicht(k, pi, ende) { Dock = DockStyle.Fill });
        Offene.Add(this);
        // Schließt das Hauptfenster, schließt auch dieses.
        var mit = ende.Register(() => { if (!IsDisposed) Close(); });
        FormClosed += (_, _) => { mit.Dispose(); Offene.Remove(this); };
    }
}
