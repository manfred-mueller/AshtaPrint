using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using AshtaPrint.Kern;
using ComDaten = System.Runtime.InteropServices.ComTypes.IDataObject;
using Daten = System.Windows.Forms.IDataObject;

namespace AshtaPrint;

/// <summary>
/// Holt ein Foto aus gezogenen oder kopierten Daten: normale Datei, Datei ohne Pfad (Handy am USB-Kabel) oder reines Bild.
/// </summary>
internal static class Ablage
{
    private const string Liste = "FileGroupDescriptorW", Inhalt = "FileContents";
    private const int MaxBytes = 100 * 1024 * 1024;

    public static bool HatFoto(Daten? d) =>
        d is not null && (d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(Liste) || d.GetDataPresent(DataFormats.Bitmap));

    public static DragDropEffects Wirkung(DragEventArgs a) =>
        !HatFoto(a.Data) ? DragDropEffects.None
        : a.AllowedEffect.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
        : a.AllowedEffect & DragDropEffects.Link;

    /// <summary>Das aufbereitete Foto oder null, wenn keins dabei ist.</summary>
    public static byte[]? Foto(Daten d)
    {
        if (d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } pfade) return AshtaPrint.Foto.Laden(pfade[0]);
        if (d.GetData(Liste) is MemoryStream s && AblageListe.Namen(s.ToArray()).Count > 0 && d is ComDaten com)
            return AshtaPrint.Foto.Laden(Lesen(com, 0));
        if (d.GetData(DataFormats.Bitmap, true) is Image b) using (b) return AshtaPrint.Foto.Aufbereiten(b);
        return null;
    }

    /// <summary>
    /// WinForms fragt „FileContents“ ohne Dateinummer ab, darauf antwortet das Handy nicht. Deshalb der direkte Weg über COM.
    /// </summary>
    private static byte[] Lesen(ComDaten d, int nummer)
    {
        var format = new FORMATETC
        {
            cfFormat = unchecked((short)DataFormats.GetFormat(Inhalt).Id),
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = nummer,
            tymed = TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL,
        };
        d.GetData(ref format, out var m);
        try
        {
            return m.tymed switch
            {
                TYMED.TYMED_ISTREAM => AusStrom(m.unionmember),
                TYMED.TYMED_HGLOBAL => AusSpeicher(m.unionmember),
                _ => throw new IOException("Windows hat das Foto in einer unbekannten Form geliefert."),
            };
        }
        finally { ReleaseStgMedium(ref m); }
    }

    private static byte[] AusStrom(IntPtr zeiger)
    {
        var strom = (IStream)Marshal.GetObjectForIUnknown(zeiger);
        var gelesen = Marshal.AllocCoTaskMem(sizeof(int));
        try
        {
            using var ziel = new MemoryStream();
            var puffer = new byte[256 * 1024];
            while (true)
            {
                Marshal.WriteInt32(gelesen, 0);
                strom.Read(puffer, puffer.Length, gelesen);
                int n = Marshal.ReadInt32(gelesen);
                if (n <= 0) return ziel.ToArray();
                ziel.Write(puffer, 0, n);
                if (ziel.Length > MaxBytes) throw new IOException("Die Datei ist zu groß für ein Foto.");
            }
        }
        finally { Marshal.FreeCoTaskMem(gelesen); Marshal.ReleaseComObject(strom); }
    }

    private static byte[] AusSpeicher(IntPtr h)
    {
        long n = (long)GlobalSize(h);
        if (n > MaxBytes) throw new IOException("Die Datei ist zu groß für ein Foto.");
        var p = GlobalLock(h);
        if (p == IntPtr.Zero) throw new IOException("Das Foto ließ sich nicht lesen.");
        try { var b = new byte[n]; Marshal.Copy(p, b, 0, b.Length); return b; }
        finally { GlobalUnlock(h); }
    }

    [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref STGMEDIUM m);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr h);
    [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr h);
}
