using System.IO.Compression;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public sealed class AshtaCamPaketTests : IDisposable
{
    private readonly string _o = Directory.CreateTempSubdirectory("ashtacam").FullName;
    private string Ziel => Path.Combine(_o, "fest", "AshtaCam");
    public AshtaCamPaketTests() => Directory.CreateDirectory(Path.Combine(_o, "fest"));
    public void Dispose() => Directory.Delete(_o, true);

    private string Zip(string name, params (string Pfad, string Inhalt)[] dateien)
    {
        var p = Path.Combine(_o, name);
        using var z = ZipFile.Open(p, ZipArchiveMode.Create);
        foreach (var (pfad, inhalt) in dateien) { using var w = new StreamWriter(z.CreateEntry(pfad).Open()); w.Write(inhalt); }
        return p;
    }
    private string Gut(string name, string fassung) => Zip(name, ("AshtaCam/AshtaCam.exe", fassung), ("AshtaCam/go2rtc/go2rtc.exe", "g"), ("anderes.txt", "x"));

    [Fact]
    public void Zip_wird_eingerichtet_und_spaeter_ersetzt()
    {
        var alt = Gut("AshtaCam-0.1.zip", "1");
        var exe = AshtaCamPaket.Einrichten(alt, Ziel, _ => true);
        Assert.Equal("1", File.ReadAllText(exe));

        var neu = Gut("AshtaCam-0.2.zip", "2");
        Assert.Equal("2", File.ReadAllText(AshtaCamPaket.Einrichten(neu, Ziel, _ => true)));
        Assert.Equal([Ziel], Directory.GetDirectories(Path.Combine(_o, "fest")));   // nichts bleibt liegen
    }

    [Fact]
    public void Mitgeliefertes_AshtaCam_nimmt_das_go2rtc_von_AshtaPrint()
    {
        var app = Path.Combine(_o, "AshtaPrint");
        Directory.CreateDirectory(Path.Combine(app, "AshtaCam"));
        File.WriteAllText(Path.Combine(app, "AshtaCam", "AshtaCam.exe"), "1");
        Assert.Null(AshtaCamPaket.Mitgeliefert(app));   // ohne go2rtc geht es nicht
        Directory.CreateDirectory(Path.Combine(app, "go2rtc"));
        File.WriteAllText(Path.Combine(app, "go2rtc", "go2rtc.exe"), "g");
        var exe = AshtaCamPaket.Einrichten(AshtaCamPaket.Mitgeliefert(app)!, Ziel, _ => true);
        Assert.Equal("1", File.ReadAllText(exe));
        Assert.Equal("g", File.ReadAllText(Path.Combine(Ziel, "go2rtc", "go2rtc.exe")));
        Assert.Null(AshtaCamPaket.Mitgeliefert(_o));
    }

    [Theory]
    [InlineData("0.1.2.0", "0.1.3.0", true)]
    [InlineData("0.1.3.0", "0.1.3.0", false)]
    [InlineData("0.2.0.0", "0.1.3.0", false)]
    [InlineData("0.1.9.0", "0.1.10.0", true)]
    [InlineData(null, "0.1.3.0", false)]
    [InlineData("0.1.3.0", null, false)]
    public void Nur_eine_neuere_Fassung_ersetzt(string? da, string? neu, bool lohnt) =>
        Assert.Equal(lohnt, AshtaCamPaket.Lohnt(da is null ? null : Version.Parse(da), neu is null ? null : Version.Parse(neu)));

    [Fact]
    public void Entpackter_Ordner_wird_kopiert()
    {
        ZipFile.ExtractToDirectory(Gut("x.zip", "1"), Path.Combine(_o, "AshtaCam-0.1.0-Test"));
        var exe = Path.Combine(_o, "AshtaCam-0.1.0-Test", "AshtaCam", "AshtaCam.exe");
        Assert.True(File.Exists(AshtaCamPaket.Einrichten(exe, Ziel, _ => true)));
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public void Unpassendes_Paket_laesst_das_alte_stehen()
    {
        var exe = AshtaCamPaket.Einrichten(Gut("a.zip", "1"), Ziel, _ => true);
        Assert.Throws<InvalidOperationException>(() => AshtaCamPaket.Einrichten(Gut("b.zip", "2"), Ziel, _ => false));
        Assert.Throws<InvalidOperationException>(() => AshtaCamPaket.Einrichten(Zip("c.zip", ("AshtaCam.exe", "2")), Ziel, _ => true));
        Assert.Throws<InvalidOperationException>(() => AshtaCamPaket.Einrichten(Zip("d.zip", ("x.txt", "2")), Ziel, _ => true));
        Assert.Throws<InvalidDataException>(() => AshtaCamPaket.Einrichten(Zip("e.zip", ("AshtaCam.exe", "2"), ("go2rtc/go2rtc.exe", "g"), ("../../boese.txt", "x")), Ziel, _ => true));
        Assert.Equal("1", File.ReadAllText(exe));
        Assert.Empty(Directory.GetFiles(_o, "boese.txt", SearchOption.AllDirectories));
    }
}
