using System.Buffers.Binary;
using System.Text;

namespace AshtaPrint.Kern;

/// <summary>
/// Liest die Dateiliste, mit der Windows Dateien ohne eigenen Pfad übergibt (FILEGROUPDESCRIPTORW).
/// So kommen zum Beispiel Fotos von einem per USB angeschlossenen Handy an.
/// </summary>
public static class AblageListe
{
    private const int Eintrag = 592, NameAb = 72, NameLaenge = 520;

    public static IReadOnlyList<string> Namen(ReadOnlySpan<byte> d)
    {
        var namen = new List<string>();
        if (d.Length < 4) return namen;
        uint anzahl = Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(d), (uint)((d.Length - 4) / Eintrag));
        for (int i = 0; i < anzahl; i++)
        {
            var name = Encoding.Unicode.GetString(d.Slice(4 + i * Eintrag + NameAb, NameLaenge));
            int ende = name.IndexOf('\0');
            namen.Add(ende < 0 ? name : name[..ende]);
        }
        return namen;
    }
}
