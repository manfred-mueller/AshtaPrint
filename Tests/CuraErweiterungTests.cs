using System.IO.Compression;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public class CuraErweiterungTests
{
    const string Paket = """{"AshtaPrint":{"package_info":{"package_id":"AshtaPrint","package_version":"1.0.1"},"filename":"x"}}""";

    // Aufbau wie in der packages.json von Cura 5.14.1
    static string Liste(string da = "{}", string kommt = "{}", string geht = "[]") =>
        "{\"version\":1,\"installed\":" + da + ",\"to_install\":" + kommt + ",\"to_remove\":" + geht + ",\"dismissed\":[]}";

    [Fact]
    public void Stand_der_Erweiterung()
    {
        var v = new Version(1, 0, 1);
        Assert.Equal(ErweiterungsStand.Fehlt, CuraErweiterung.Stand(Liste(), v));
        Assert.Equal(ErweiterungsStand.Fehlt, CuraErweiterung.Stand("{}", v));
        Assert.Equal(ErweiterungsStand.Da, CuraErweiterung.Stand(Liste(da: Paket), v));
        Assert.Equal(ErweiterungsStand.Veraltet, CuraErweiterung.Stand(Liste(da: Paket), new Version(1, 0, 2)));
        Assert.Equal(ErweiterungsStand.NachNeustart, CuraErweiterung.Stand(Liste(kommt: Paket), v));
        Assert.Equal(ErweiterungsStand.NachNeustart, CuraErweiterung.Stand(Liste(da: Paket, kommt: Paket), v));
        Assert.Equal(ErweiterungsStand.Fehlt, CuraErweiterung.Stand(Liste(da: Paket, geht: "[\"AshtaPrint\"]"), v));
    }

    [Fact]
    public void Version_aus_dem_Paket()
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        using (var w = new StreamWriter(z.CreateEntry("package.json").Open())) w.Write("""{"package_id":"AshtaPrint","package_version":"1.2.3"}""");
        m.Position = 0;
        Assert.Equal(new Version(1, 2, 3), CuraErweiterung.VersionLesen(m));
    }
}
