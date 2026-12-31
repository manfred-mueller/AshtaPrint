using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

namespace AshtaPrint;

/// <summary>
/// AshtaPrint läuft je Windows-Konto nur einmal. Ein zweiter Start, zum Beispiel aus Cura, reicht seine Datei an das
/// laufende Fenster weiter. Die Leitung dafür ist nur für dasselbe Konto offen.
/// </summary>
internal static class Einzelstart
{
    private static readonly string Name = $"AshtaPrint.{Environment.UserDomainName}.{Environment.UserName}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}"
        .Replace('\\', '_').Replace('/', '_');
    private const int LaengsterPfad = 32 * 1024;

    /// <summary>Die Druckdatei aus den Startangaben, falls es eine gibt.</summary>
    public static string? Datei(string[] args)
    {
        if (args.Length == 0) return null;
        try { return Path.GetFullPath(args[0]) is var p && IstDruckdatei(p) ? p : null; }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    public static bool IstDruckdatei(string pfad) => Path.GetExtension(pfad).ToLowerInvariant() is ".gcode" or ".gco" or ".g";

    /// <summary>Null, wenn AshtaPrint schon läuft. Sonst hält der Rückgabewert den Platz, bis er freigegeben wird.</summary>
    public static Mutex? Belegen()
    {
        var m = new Mutex(true, "Local\\" + Name, out var neu);
        if (neu) return m;
        m.Dispose();
        return null;
    }

    /// <summary>Holt das laufende Fenster nach vorn und gibt ihm die Datei. False, wenn es nicht antwortet.</summary>
    public static bool Weitergeben(string? datei)
    {
        try
        {
            using var p = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            p.Connect(8000);   // Beim Start der ersten Fassung ist die Leitung noch nicht gleich da.
            if (GetNamedPipeServerProcessId(p.SafePipeHandle, out var pid)) AllowSetForegroundWindow(pid);
            using var w = new BinaryWriter(p, Encoding.UTF8);
            w.Write(datei ?? "");
            w.Flush();
            return p.ReadByte() == 1;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Wartet im Hintergrund auf weitere Starts. „annehmen“ läuft nicht im Fenster-Thread.</summary>
    public static async Task HorchenAsync(Action<string?> annehmen, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var p = new NamedPipeServerStream(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await p.WaitForConnectionAsync(ct);
                using var zeit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                zeit.CancelAfter(3000);   // Wer nichts schickt, soll die Leitung nicht blockieren.
                var text = await LesenAsync(p, zeit.Token);
                if (text is null) continue;
                annehmen(Datei([text]));
                p.WriteByte(1);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { try { await Task.Delay(500, ct); } catch (OperationCanceledException) { } }
        }
    }

    // Gegenstück zu BinaryWriter.Write(string): Länge in 7-Bit-Häppchen, dann UTF-8.
    private static async Task<string?> LesenAsync(Stream s, CancellationToken ct)
    {
        int laenge = 0;
        var b = new byte[1];
        for (int i = 0; ; i += 7)
        {
            if (i > 21 || await s.ReadAsync(b, ct) == 0) return null;
            laenge |= (b[0] & 0x7F) << i;
            if (b[0] < 0x80) break;
        }
        if (laenge > LaengsterPfad) return null;
        var daten = new byte[laenge];
        await s.ReadExactlyAsync(daten, ct);
        return Encoding.UTF8.GetString(daten);
    }

    [DllImport("kernel32", SetLastError = true)] private static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint pid);
    [DllImport("user32")] private static extern bool AllowSetForegroundWindow(uint pid);
}
