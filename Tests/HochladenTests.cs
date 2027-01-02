using System.Net;
using System.Text;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public class HochladenTests
{
    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        public HttpRequestMessage? Anfrage;
        public string Text = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Anfrage = r;
            if (r.Content is not null) Text = await r.Content.ReadAsStringAsync(ct);
            return f(r);
        }
    }
    static HttpResponseMessage J(string s, HttpStatusCode c = HttpStatusCode.Created) => new(c) { Content = new StringContent(s, Encoding.UTF8, "application/json") };
    static MemoryStream Gcode => new(Encoding.UTF8.GetBytes("G28\n; ä\n"));
    const string Antwort = """{"done":true,"effectivePrint":true,"files":{"local":{"name":"Benchy 1.gcode","path":"Benchy_1.gcode","origin":"local"}}}""";

    [Fact]
    public async Task Hochladen_und_drucken()
    {
        var h = new Fake(_ => J(Antwort));
        using var c = new OctoPrintClient("octopi.local", "geheim", h);
        var r = await c.HochladenAsync("Benchy 1.gcode", Gcode, drucken: true, ueberschreiben: false);
        Assert.Equal(new Hochgeladen("Benchy_1.gcode", true), r);
        Assert.Equal("http://octopi.local/api/files/local", h.Anfrage!.RequestUri!.ToString());
        Assert.Equal("Bearer geheim", h.Anfrage.Headers.Authorization!.ToString());
        Assert.Contains("name=\"file\"; filename=\"Benchy 1.gcode\"", h.Text);
        Assert.Contains("G28\n; ä\n", h.Text);
        Assert.Contains("name=\"print\"\r\n\r\ntrue\r\n", h.Text);
        Assert.Contains("name=\"noOverwrite\"\r\n\r\ntrue\r\n", h.Text);
    }

    [Fact]
    public async Task Nur_hochladen_startet_nichts_und_Umlaute_bleiben()
    {
        var h = new Fake(_ => J("""{"done":true,"files":{"local":{"name":"Öse.gcode","path":"Ose.gcode"}}}"""));
        using var c = new OctoPrintClient("octopi.local", "k", h);
        Assert.False((await c.HochladenAsync("Öse.gcode", Gcode, drucken: false, ueberschreiben: true)).DruckGestartet);
        Assert.Contains("filename*=utf-8''%C3%96se.gcode", h.Text);
        Assert.Contains("name=\"print\"\r\n\r\nfalse\r\n", h.Text);
        Assert.Contains("name=\"noOverwrite\"\r\n\r\nfalse\r\n", h.Text);
    }

    [Fact]
    public async Task Druck_der_nicht_startet_wird_gemeldet()
    {
        using var c = new OctoPrintClient("octopi.local", "k", new Fake(_ => J(Antwort.Replace("\"effectivePrint\":true", "\"effectivePrint\":false"))));
        Assert.False((await c.HochladenAsync("a.gcode", Gcode, drucken: true, ueberschreiben: false)).DruckGestartet);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, false, "File Upload")]
    [InlineData(HttpStatusCode.Forbidden, true, "File Delete")]
    [InlineData(HttpStatusCode.Conflict, false, "schon eine Datei")]
    [InlineData(HttpStatusCode.Conflict, true, "gerade gedruckt")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, false, "zu groß")]
    [InlineData(HttpStatusCode.InternalServerError, false, "500")]
    public async Task Ablehnung_wird_verstaendlich_erklaert(HttpStatusCode code, bool ueberschreiben, string erwartet)
    {
        using var c = new OctoPrintClient("octopi.local", "k", new Fake(_ => J("{}", code)));
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => c.HochladenAsync("a.gcode", Gcode, false, ueberschreiben));
        Assert.Contains(erwartet, ex.Message);
    }

    [Fact]
    public async Task Abriss_beim_Drucken_behauptet_nichts_ueber_den_Druck()
    {
        using var c = new OctoPrintClient("octopi.local", "k", new Fake(_ => throw new HttpRequestException("weg")));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => c.HochladenAsync("a.gcode", Gcode, true, false));
        Assert.Contains("weiß AshtaPrint nicht", ex.Message);
    }

    [Theory]
    [InlineData("Benchy 1.gcode", true)]
    [InlineData("BENCHY_1.gcode", true)]
    [InlineData("Benchy 2.gcode", false)]
    public async Task Vorhandene_Datei_wird_erkannt(string name, bool da)
    {
        using var c = new OctoPrintClient("octopi.local", "k", new Fake(_ => J("""{"files":[{"type":"machinecode","name":"Benchy_1.gcode","display":"Benchy 1.gcode","path":"Benchy_1.gcode"}]}""", HttpStatusCode.OK)));
        Assert.Equal(da, await c.GibtEsSchonAsync(name));
    }

    static HttpResponseMessage Pi(HttpRequestMessage r, long datum, HttpStatusCode druck) => r.Method == HttpMethod.Get
        ? J($$"""{"name":"Öse 1.gcode","size":9,"date":{{datum}} }""", HttpStatusCode.OK) : new(druck);
    static readonly PiStand Stand = new("Öse 1.gcode", 9, 1700000000);

    [Fact]
    public async Task Datei_auf_dem_Pi_drucken()
    {
        var h = new Fake(r => Pi(r, 1700000000, HttpStatusCode.NoContent));
        using var c = new OctoPrintClient("octopi.local", "k", h);
        Assert.Equal(Stand, await c.StandAsync("Öse 1.gcode"));
        await c.DruckenAsync(Stand);
        Assert.Equal(HttpMethod.Post, h.Anfrage!.Method);
        Assert.EndsWith("/api/files/local/%C3%96se%201.gcode", h.Anfrage.RequestUri!.AbsoluteUri);
        Assert.Equal("""{"command":"select","print":true}""", h.Text);
    }

    [Fact]
    public async Task Ersetzte_oder_fehlende_Datei_wird_nicht_gedruckt()
    {
        var h = new Fake(r => Pi(r, 1700000999, HttpStatusCode.NoContent));
        using var c = new OctoPrintClient("octopi.local", "k", h);
        await Assert.ThrowsAsync<DateiVeraendert>(() => c.DruckenAsync(Stand));
        Assert.Equal(HttpMethod.Get, h.Anfrage!.Method);
        using var weg = new OctoPrintClient("octopi.local", "k", new Fake(_ => new(HttpStatusCode.NotFound)));
        await Assert.ThrowsAsync<DateiVeraendert>(() => weg.DruckenAsync(Stand));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "File Select")]
    [InlineData(HttpStatusCode.Conflict, "nicht bereit")]
    public async Task Abgelehnter_Druck_wird_erklaert(HttpStatusCode code, string erwartet)
    {
        using var c = new OctoPrintClient("octopi.local", "k", new Fake(r => Pi(r, 1700000000, code)));
        Assert.Contains(erwartet, (await Assert.ThrowsAnyAsync<Exception>(() => c.DruckenAsync(Stand))).Message);
    }
}
