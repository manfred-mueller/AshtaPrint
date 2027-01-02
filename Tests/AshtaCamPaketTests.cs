using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public sealed class AshtaCamPaketTests : IDisposable
{
    private readonly string _o = Directory.CreateTempSubdirectory("ashtacam").FullName;
    private string Ziel => Path.Combine(_o, "fest", "AshtaCam");
    private string App => Path.Combine(_o, "AshtaPrint");
    public AshtaCamPaketTests() => Directory.CreateDirectory(Path.Combine(_o, "fest"));
    public void Dispose() => Directory.Delete(_o, true);

    private string Beilegen(string fassung, bool go2rtc = true)
    {
        Directory.CreateDirectory(Path.Combine(App, "AshtaCam"));
        Directory.CreateDirectory(Path.Combine(App, "go2rtc"));
        var exe = Path.Combine(App, "AshtaCam", "AshtaCam.exe");
        File.WriteAllText(exe, fassung);
        if (go2rtc) File.WriteAllText(Path.Combine(App, "go2rtc", "go2rtc.exe"), "g");
        else File.Delete(Path.Combine(App, "go2rtc", "go2rtc.exe"));
        return exe;
    }

    [Fact]
    public void Mitgeliefertes_wird_samt_go2rtc_eingerichtet_und_spaeter_ersetzt()
    {
        Beilegen("1");
        var exe = AshtaCamPaket.Einrichten(AshtaCamPaket.Mitgeliefert(App)!, Ziel, _ => true);
        Assert.Equal("1", File.ReadAllText(exe));
        Assert.Equal("g", File.ReadAllText(Path.Combine(Ziel, "go2rtc", "go2rtc.exe")));

        Beilegen("2");
        Assert.Equal("2", File.ReadAllText(AshtaCamPaket.Einrichten(AshtaCamPaket.Mitgeliefert(App)!, Ziel, _ => true)));
        Assert.Equal([Ziel], Directory.GetDirectories(Path.Combine(_o, "fest")));   // nichts bleibt liegen
    }

    [Fact]
    public void Ohne_AshtaCam_oder_go2rtc_liegt_nichts_bei()
    {
        Assert.Null(AshtaCamPaket.Mitgeliefert(App));
        Beilegen("1", go2rtc: false);
        Assert.Null(AshtaCamPaket.Mitgeliefert(App));
    }

    [Theory]
    [InlineData("0.1.3.0", "0.12.0.75", true)]
    [InlineData("0.12.0.75", "0.12.0.76", true)]
    [InlineData("0.12.0.75", "0.12.0.75", false)]
    [InlineData("0.13.0.80", "0.12.0.75", false)]
    [InlineData(null, "0.12.0.75", false)]
    [InlineData("0.1.3.0", null, false)]
    public void Nur_eine_neuere_Fassung_ersetzt(string? da, string? neu, bool lohnt) =>
        Assert.Equal(lohnt, AshtaCamPaket.Lohnt(da is null ? null : Version.Parse(da), neu is null ? null : Version.Parse(neu)));

    [Fact]
    public void Unvollstaendiges_laesst_das_alte_stehen()
    {
        var exe = AshtaCamPaket.Einrichten(Beilegen("1"), Ziel, _ => true);
        Assert.Throws<InvalidOperationException>(() => AshtaCamPaket.Einrichten(Beilegen("2"), Ziel, _ => false));
        Assert.Throws<InvalidOperationException>(() => AshtaCamPaket.Einrichten(Beilegen("2", go2rtc: false), Ziel, _ => true));
        Assert.Equal("1", File.ReadAllText(exe));
    }
}
