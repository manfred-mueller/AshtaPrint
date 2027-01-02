using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace AshtaCam.Kern;

/// <summary>
/// Startet das mitgelieferte go2rtc für alle Kameras. Es holt ein Bild erst dann von der Kamera, wenn es jemand ansieht.
/// Erreichbar ist es nur auf diesem PC und nur mit einem Kennwort im Pfad, das bei jedem Start neu ist.
/// </summary>
public sealed class Livebildserver : IDisposable
{
    private readonly Process _p;
    private readonly string _konfig;
    private int _zu;

    /// <summary>Adresse für den WebSocket, dahinter kommt der Name des Livebilds.</summary>
    public string Adresse { get; }
    public bool Laeuft { get { try { return _zu == 0 && !_p.HasExited; } catch (InvalidOperationException) { return false; } } }

    private Livebildserver(Process p, string konfig, string adresse) => (_p, _konfig, Adresse) = (p, konfig, adresse);

    /// <param name="bilder">Name und Quellen jedes Livebilds, samt Zugangsdaten. Klappt die erste Quelle nicht, nimmt go2rtc die nächste.</param>
    /// <param name="gestartet">Damit Windows go2rtc auch nach einem Absturz von AshtaCam beendet.</param>
    public static async Task<Livebildserver> StartenAsync(string programm, IReadOnlyDictionary<string, string[]> bilder, Action<Process>? gestartet, CancellationToken ct)
    {
        if (!File.Exists(programm))
            throw new Meldung("Der Baustein für das Livebild fehlt (go2rtc). Vielleicht hat ihn der Virenscanner entfernt.");
        for (int versuch = 1; ; versuch++)
        {
            // Zwischen Aussuchen und Benutzen kann ein anderes Programm den Anschluss belegen, dann ein neuer Versuch.
            if (await VersuchenAsync(programm, bilder, gestartet, ct) is { } s) return s;
            if (versuch == 3) throw new Meldung("Der Baustein für das Livebild (go2rtc) ließ sich nicht starten. Vielleicht blockiert ihn der Virenscanner.");
        }
    }

    private static async Task<Livebildserver?> VersuchenAsync(string programm, IReadOnlyDictionary<string, string[]> bilder, Action<Process>? gestartet, CancellationToken ct)
    {
        int port = FreierPort();
        var kennwort = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var konfig = Path.Combine(Path.GetTempPath(), $"ashtacam-{Guid.NewGuid():N}.yaml");
        var psi = new ProcessStartInfo(programm)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, ArgumentList = { "-config", konfig },
        };
        // Zugangsdaten und Kennwort stehen nur in Umgebungsvariablen, nicht in der Datei oder der Befehlszeile.
        psi.Environment["ASHTACAM_KENNWORT"] = kennwort;
        foreach (var n in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "http_proxy", "https_proxy", "all_proxy" }) psi.Environment.Remove(n);
        var y = new StringBuilder($$"""
            app:
              modules: [api, ws, http, rtsp, mp4, mjpeg]
            api:
              listen: "127.0.0.1:{{port}}"
              base_path: "/${ASHTACAM_KENNWORT}"
              allow_paths: ["/${ASHTACAM_KENNWORT}/api/ws"]
              origin: "*"
            rtsp:
              listen: ""

            """).Append(bilder.Count > 0 ? "streams:\n" : "");
        int nr = 0;
        foreach (var (name, quellen) in bilder)
        {
            y.Append($"  {name}:\n");
            foreach (var q in quellen)
            {
                psi.Environment[$"ASHTACAM_K{nr}"] = q;
                y.Append($"    - \"${{ASHTACAM_K{nr++}}}\"\n");
            }
        }
        await File.WriteAllTextAsync(konfig, y.ToString(), ct);

        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var bereit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new Livebildserver(p, konfig, $"ws://127.0.0.1:{port}/{kennwort}/api/ws?src=");
        DataReceivedEventHandler lesen = (_, a) =>
        {
            // „[api] listen addr=…“ heißt bereit, „[api] listen error=…“ heißt: Anschluss belegt.
            if (a.Data?.Contains("[api] listen") == true) bereit.TrySetResult(a.Data.Contains("addr="));
        };
        p.OutputDataReceived += lesen;
        p.ErrorDataReceived += lesen;
        p.Exited += (_, _) => bereit.TrySetResult(false);
        bool gut = false;
        try
        {
            p.Start();
            gestartet?.Invoke(p);
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            // Beim ersten Mal prüft der Virenscanner die Datei, das kann dauern.
            gut = await bereit.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            return gut ? s : null;
        }
        catch (TimeoutException) { return null; }
        catch (Win32Exception ex) { throw new Meldung("Der Baustein für das Livebild (go2rtc) ließ sich nicht starten: " + ex.Message, ex); }
        finally { if (!gut) s.Dispose(); }
    }

    private static int FreierPort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _zu, 1) == 1) return;
        try { _p.Kill(); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { /* schon beendet oder nie gestartet */ }
        _p.Dispose();
        try { File.Delete(_konfig); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
