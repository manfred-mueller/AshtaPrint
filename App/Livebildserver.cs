using AshtaPrint.Kern;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace AshtaPrint;

/// <summary>
/// Startet das mitgelieferte go2rtc für genau eine Kamera. Es wandelt den Strom der Kamera so um, dass WebView2 ihn zeigen kann.
/// Erreichbar ist es nur auf diesem PC und nur mit einem Kennwort, das bei jedem Start neu ist.
/// </summary>
internal sealed class Livebildserver : IDisposable
{
    private static readonly string Ordner = Path.Combine(AppContext.BaseDirectory, "go2rtc");
    private static readonly SafeFileHandle Gruppe = GruppeAnlegen();

    private readonly Process _p;
    private bool _zu;

    /// <summary>Seite mit dem Livebild, mit Kennwort im Pfad.</summary>
    public Uri Seite { get; }
    /// <summary>go2rtc lief schon und ist von selbst zu Ende gegangen. Kommt aus einem Hintergrund-Thread.</summary>
    public event Action? Ausgefallen;

    private Livebildserver(Process p, Uri seite) => (_p, Seite) = (p, seite);

    /// <param name="kamera">Adresse der Kamera samt Zugangsdaten.</param>
    public static async Task<Livebildserver> StartenAsync(string kamera, CancellationToken ct)
    {
        if (!File.Exists(Path.Combine(Ordner, "go2rtc.exe")) || !File.Exists(Path.Combine(Ordner, "go2rtc.yaml")))
            throw new InvalidOperationException("Der Baustein für das Livebild fehlt. Installiere AshtaPrint bitte neu. Fehlt er danach wieder, hat ihn vielleicht der Virenscanner entfernt.\n\n" + Ordner);
        for (int versuch = 1; ; versuch++)
        {
            // Zwischen Aussuchen und Benutzen kann ein anderes Programm den Anschluss belegen, dann ein neuer Versuch.
            if (await VersuchenAsync(kamera, FreierPort(), ct) is { } s) return s;
            if (versuch == 3) throw new InvalidOperationException("Der Baustein für das Livebild ließ sich nicht starten. Vielleicht blockiert ihn der Virenscanner.");
        }
    }

    private static async Task<Livebildserver?> VersuchenAsync(string kamera, int port, CancellationToken ct)
    {
        var kennwort = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var psi = new ProcessStartInfo(Path.Combine(Ordner, "go2rtc.exe"))
        {
            WorkingDirectory = Ordner, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, ArgumentList = { "-config", "go2rtc.yaml" },
        };
        // Nicht als Argumente: Die Befehlszeile eines Prozesses ist im Task-Manager zu sehen.
        psi.Environment["ASHTAPRINT_PORT"] = port.ToString();
        psi.Environment["ASHTAPRINT_KENNWORT"] = kennwort;
        psi.Environment["ASHTAPRINT_KAMERA"] = kamera;
        // Kameras stehen im eigenen Netz, dorthin führt kein Proxy.
        foreach (var n in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY" }) psi.Environment.Remove(n);

        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var bereit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new Livebildserver(p, new Uri($"http://127.0.0.1:{port}/{kennwort}/"));
        DataReceivedEventHandler lesen = (_, a) =>
        {
            // „[api] listen addr=…“ heißt bereit, „[api] listen error=…“ heißt: Anschluss belegt.
            if (a.Data?.Contains("[api] listen") == true) bereit.TrySetResult(a.Data.Contains("addr="));
        };
        p.OutputDataReceived += lesen;
        p.ErrorDataReceived += lesen;
        p.Exited += (_, _) => { if (!bereit.TrySetResult(false) && !s._zu) s.Ausgefallen?.Invoke(); };
        bool gut = false;
        try
        {
            p.Start();
            Absichern(p);
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            // Beim ersten Mal prüft der Virenscanner die Datei, das kann dauern.
            gut = await bereit.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            return gut ? s : null;
        }
        catch (TimeoutException) { return null; }
        catch (Win32Exception ex) { throw new InvalidOperationException("Der Baustein für das Livebild ließ sich nicht starten.\n\n" + Klartext.Fuer(ex), ex); }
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
        if (_zu) return;
        _zu = true;
        try { _p.Kill(); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { /* schon beendet oder nie gestartet */ }
        _p.Dispose();
    }

    /// <summary>Windows beendet den Prozess, sobald AshtaPrint weg ist, auch nach einem Absturz.</summary>
    public static void Absichern(Process p) => AssignProcessToJobObject(Gruppe, p.SafeHandle);

    private static SafeFileHandle GruppeAnlegen()
    {
        var g = CreateJobObjectW(0, null);
        var i = new Grenzen { LimitFlags = 0x2000 };   // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        SetInformationJobObject(g, 9, ref i, Marshal.SizeOf<Grenzen>());   // JobObjectExtendedLimitInformation
        return g;
    }

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Grenzen
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern SafeFileHandle CreateJobObjectW(nint sicherheit, string? name);
    [DllImport("kernel32")] private static extern bool SetInformationJobObject(SafeFileHandle gruppe, int art, ref Grenzen info, int laenge);
    [DllImport("kernel32")] private static extern bool AssignProcessToJobObject(SafeFileHandle gruppe, SafeProcessHandle prozess);
}
