using System.Net;
using System.Text;
using System.Text.Json;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public class DruckerdisplayTests
{
    sealed class Pi : HttpMessageHandler
    {
        public readonly List<string> Befehle = [];
        public HttpStatusCode Antwort = HttpStatusCode.NoContent;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Assert.EndsWith("/api/printer/command", r.RequestUri!.AbsolutePath);
            using var d = JsonDocument.Parse(await r.Content!.ReadAsStringAsync(ct));
            Befehle.AddRange(d.RootElement.GetProperty("commands").EnumerateArray().Select(x => x.GetString()!));
            return new(Antwort);
        }
    }

    readonly Pi _pi = new();
    readonly List<DisplayBefehl> _gewaehlt = [];
    double _uhr = 5000;
    readonly Druckerdisplay _d;

    public DruckerdisplayTests()
    {
        _d = new(new OctoPrintClient("http://pi", "k", _pi)) { Sekunden = () => _uhr };
        _d.Gewaehlt += _gewaehlt.Add;
    }

    Task Kommt(string art = "current", bool da = true, double? pi = null, params string[] zeilen)
    {
        var t = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            [art] = new { serverTime = pi ?? _uhr + 1e9, state = new { flags = new { operational = da } }, logs = zeilen },
        });
        return _d.AuswertenAsync(JsonDocument.Parse(t).RootElement);
    }
    Task Erkannt() => Kommt(zeilen: "<<< //action:ashtaprint version 1");

    [Theory]
    [InlineData("<<< //action:ashtaprint ausschalten", DisplayBefehl.Ausschalten)]
    [InlineData("<<< //action:ashtaprint gut", DisplayBefehl.Gut)]
    [InlineData("<<< //action:ashtaprint schlecht", DisplayBefehl.Schlecht)]
    [InlineData("Recv: //action:ashtaprint foto", DisplayBefehl.Foto)]
    [InlineData(">>> M118 //action:ashtaprint ausschalten", null)]
    [InlineData("<<< echo://action:ashtaprint ausschalten", null)]
    [InlineData("<<< //action:ashtaprint ausschalten jetzt", null)]
    [InlineData("<<< //action:ashtaprint tanzen", null)]
    [InlineData("<<< //action:ashtaprintx foto", null)]
    [InlineData("<<< //action:ashtaprint", null)]
    public void Zeilen(string zeile, DisplayBefehl? was) => Assert.Equal((null, was), Druckerdisplay.Lesen(zeile));

    [Fact]
    public async Task Fragt_einmal_nach_der_Firmware_und_bleibt_sonst_still()
    {
        await Kommt("history");
        await Kommt();
        await Kommt(zeilen: "<<< //action:ashtaprint ausschalten");
        await _d.ZeigenAsync("Hallo");
        await _d.RestzeitAsync(50, TimeSpan.FromMinutes(30), true);
        Assert.Equal(["M115"], _pi.Befehle);
        Assert.Empty(_gewaehlt);
        Assert.Null(_d.Version);
    }

    [Fact]
    public async Task Mit_passender_Firmware_zaehlt_jeder_Tastendruck_einmal()
    {
        await Erkannt();
        await Kommt(zeilen: ["<<< //action:ashtaprint gut", "<<< //action:ashtaprint foto"]);
        Assert.Equal(1, _d.Version);
        Assert.Equal([DisplayBefehl.Gut, DisplayBefehl.Foto], _gewaehlt);
    }

    [Fact]
    public async Task Alte_Zeilen_loesen_nichts_aus()
    {
        await Erkannt();
        await Kommt("history", zeilen: "<<< //action:ashtaprint ausschalten");
        Assert.Empty(_gewaehlt);
        // Der PC war im Ruhezustand: Die Nachricht ist zehn Minuten alt.
        double damals = _uhr + 1e9;
        _uhr += 600;
        await Kommt(pi: damals, zeilen: ["<<< //action:ashtaprint ausschalten", "<<< //action:ashtaprint foto", "<<< //action:ashtaprint gut"]);
        Assert.Equal([DisplayBefehl.Gut], _gewaehlt);
    }

    [Fact]
    public async Task Nach_einer_Trennung_gilt_die_Firmware_als_unbekannt()
    {
        await Erkannt();
        await Kommt(da: false);
        Assert.Null(_d.Version);
        await Kommt(zeilen: "<<< //action:ashtaprint ausschalten");
        Assert.Empty(_gewaehlt);
        Assert.Equal(["M115"], _pi.Befehle);
    }

    [Fact]
    public async Task Restzeit_hoechstens_jede_Minute()
    {
        await Erkannt();
        await _d.RestzeitAsync(41.9, TimeSpan.FromMinutes(117.2), true);
        _uhr += 30; await _d.RestzeitAsync(42, TimeSpan.FromMinutes(116), true);
        _uhr += 30; await _d.RestzeitAsync(42.4, TimeSpan.FromMinutes(116), true);
        _uhr += 60; await _d.RestzeitAsync(42.9, TimeSpan.FromMinutes(116), true);
        await _d.RestzeitAsync(43, null, true);
        Assert.Equal(["M73 P41 R118", "M73 P42 R116"], _pi.Befehle);
    }

    [Fact]
    public async Task Nur_harmlose_Befehle()
    {
        var c = new OctoPrintClient("http://pi", "k", _pi);
        foreach (var b in new[] { "G28", "M104 S200", "M117 a\nG28", "M1170", "m115" })
            await Assert.ThrowsAsync<ArgumentException>(() => c.DruckerbefehlAsync(default, b));
        Assert.Empty(_pi.Befehle);
    }

    [Fact]
    public void Fehlende_Rechte()
    {
        (string, string)[] noetig = [("MONITOR_TERMINAL", "Terminal"), ("CONTROL", "Steuerung")];
        Assert.Equal(["Steuerung"], new Sitzung("a", "b", ["STATUS", "MONITOR_TERMINAL"]).Fehlt(noetig));
        Assert.Empty(new Sitzung("a", "b", ["ADMIN"]).Fehlt(noetig));
        Assert.Equal("ws://pi:81/x/sockjs/websocket", new OctoPrintClient("pi:81/x").PushAdresse.ToString());
    }

    [Fact]
    public async Task Eigene_Werte_kommen_nicht_zurueck()
    {
        // OctoPrint meldet hier 90 % und 5 Minuten, das waren früher gesendete Werte. Die Stelle in der Datei sagt 25 %.
        using var c = new OctoPrintClient("http://pi", "k", new Fest(r => r.Contains("/job")
            ? """{"state":"Printing","job":{"file":{"name":"a.gcode","path":"a.gcode","origin":"local","size":1000}},"progress":{"completion":90,"filepos":250,"printTime":600,"printTimeLeft":300}}"""
            : r.Contains("/downloads") ? Datei : r.Contains("/files") ? """{"size":1000,"refs":{"download":"http://pi/downloads/a"}}""" : "{}"));
        var s = await c.StatusAsync();
        Assert.Equal(25, s.Prozent);
        var z = new Restzeit();
        z.Schaetzen(c, s);
        Assert.Null(z.FuersDisplay);
        await z.Laden!;
        Assert.Equal(z.Schaetzen(c, s), z.FuersDisplay);
        Assert.NotNull(z.FuersDisplay);
    }
    const string Datei = ";TIME:3000\nG1\n;TIME_ELAPSED:1500\nG1\n;TIME_ELAPSED:3000\n";

    [Fact]
    public async Task Datei_mit_eigenem_M73_wird_erkannt()
    {
        Assert.False((await Zeitplan.LesenAsync(new MemoryStream(Encoding.ASCII.GetBytes(Datei))))!.HatM73);
        Assert.True((await Zeitplan.LesenAsync(new MemoryStream(Encoding.ASCII.GetBytes("M73 P0 R50\n" + Datei))))!.HatM73);
    }

    sealed class Fest(Func<string, string> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(f(r.RequestUri!.PathAndQuery)) });
    }
}
