using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AshtaCam;

/// <summary>Windows beendet alle Prozesse der Gruppe, sobald AshtaCam weg ist, auch nach einem Absturz.</summary>
internal static class Gruppe
{
    private static readonly SafeFileHandle Griff = Anlegen();

    public static void Aufnehmen(Process p) => AssignProcessToJobObject(Griff, p.SafeHandle);

    private static SafeFileHandle Anlegen()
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
