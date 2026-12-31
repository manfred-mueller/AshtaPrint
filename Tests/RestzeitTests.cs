using System.Net;
using System.Text;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public class RestzeitTests
{
    static readonly DateTime Jetzt = new(2026, 12, 31, 15, 23, 40);

    [Fact]
    public void Vorhersage_zwischen_zwei_Schichten()
    {
        var b = Encoding.ASCII.GetBytes("G1\n;TIME_ELAPSED:100.5\nG1 X1\nG1 X2\n;TIME_ELAPSED:200.5\nG1\n");
        var mitte = Restzeit.Vorhergesagt(b, 5000, 5000 + 29, null);
        Assert.InRange(mitte!.Value, 110, 190);
        Assert.Equal(200.5, Restzeit.Vorhergesagt(b, 5000, 5000 + b.Length, null));   // hinter der letzten Angabe
        Assert.Equal(100.5, Restzeit.Vorhergesagt(b, 5000, 5000, null));              // vor der ersten
        Assert.InRange(Restzeit.Vorhergesagt(b, 0, 8, null)!.Value, 1, 99);           // erste Schicht, zählt ab 0
        Assert.InRange(Restzeit.Vorhergesagt(b, 5000, 5000 + b.Length - 2, 300)!.Value, 201, 299);   // letzte Schicht, zählt bis zum Ende
        Assert.Null(Restzeit.Vorhergesagt("G1 X1\nG1 X2\n"u8, 0, 5, 300));
        Assert.Null(Restzeit.Vorhergesagt("G1 X1\nG1 X2\n"u8, 5000, 5005, null));
    }

    [Fact]
    public void Rest_folgt_dem_echten_Tempo()
    {
        // Genau nach Plan, nur 6 Minuten geheizt
        Assert.Equal(3600, Restzeit.Rest(7200, 3600, 3960).TotalSeconds, 1);
        // Gerade erst losgelegt: Vorhersage von Cura
        Assert.Equal(27060, Restzeit.Rest(27060, 0, 300).TotalSeconds, 1);
        // Lange 20 % langsamer
        Assert.InRange(Restzeit.Rest(27060, 13530, 13530 * 1.2 + 360).TotalSeconds, 13530 * 1.15, 13530 * 1.2);
    }

    [Fact]
    public void Eine_Zeit_und_ein_Rest_die_zusammenpassen()
    {
        Assert.Equal(", noch etwa 2 h 52 min   |   Fertig gegen 18:15 Uhr (geschätzt)", Restzeit.Text(TimeSpan.FromMinutes(171), true, Jetzt));
        Assert.Equal(", noch etwa 0 h 04 min   |   Fertig gegen 15:27 Uhr (geschätzt)", Restzeit.Text(TimeSpan.FromMinutes(4), true, Jetzt));
        Assert.Equal(", noch etwa 10 h 02 min   |   Fertig morgen gegen 01:25 Uhr (geschätzt)", Restzeit.Text(TimeSpan.FromHours(10), true, Jetzt));
        Assert.DoesNotContain("Fertig", Restzeit.Text(TimeSpan.FromHours(1), false, Jetzt));
        Assert.Equal("", Restzeit.Text(null, true, Jetzt));
    }

    sealed class Pi(string datei, bool teilabrufe) : HttpMessageHandler
    {
        public int Abrufe;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            if (r.RequestUri!.AbsolutePath.StartsWith("/api/"))
                return Task.FromResult(new HttpResponseMessage { Content = new StringContent("""{"refs":{"download":"/downloads/files/local/a.gcode"}}""") });
            Abrufe++;
            var b = Encoding.ASCII.GetBytes(datei);
            if (!teilabrufe) return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(b) });
            var w = r.Headers.Range!.Ranges.Single();
            int von = (int)w.From!, bis = (int)Math.Min(w.To!.Value, b.Length - 1);
            var a = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(b[von..(bis + 1)]) };
            a.Content.Headers.ContentRange = new(von, bis, b.Length);
            return Task.FromResult(a);
        }
    }

    static DruckStatus Status(double gedruckt, long stelle) => new("Printing", 215, 215, 60, 60, "a.gcode", "local", "a.gcode", 44, TimeSpan.FromHours(6), null, TimeSpan.FromSeconds(gedruckt), stelle);
    static string Datei(string zusatz = "")
    {
        var s = new StringBuilder(";FLAVOR:Marlin\n;TIME:10000\n");
        for (int i = 1; i <= 100; i++) s.Append($";LAYER:{i - 1}\n").Append(new string('x', 20000)).Append(zusatz.Length > 0 ? zusatz : $"\n;TIME_ELAPSED:{i * 100}.0\n");
        return s.ToString();
    }

    [Fact]
    public async Task Schaetzt_waehrend_des_Drucks_mit_wenigen_Abrufen()
    {
        var datei = Datei();
        var pi = new Pi(datei, true);
        using var c = new OctoPrintClient("octopi.local", "k", pi);
        var r = new Restzeit();
        Assert.Equal(5000, (await r.SchaetzenAsync(c, Status(5000, datei.Length / 2)))!.Value.TotalSeconds, 60d);
        Assert.Equal(4995, (await r.SchaetzenAsync(c, Status(5005, datei.Length / 2)))!.Value.TotalSeconds, 60d);
        Assert.Equal(2, pi.Abrufe);
        await r.SchaetzenAsync(c, Status(5200, datei.Length / 2));
        Assert.Equal(3, pi.Abrufe);
    }

    [Fact]
    public async Task Kleine_Datei_kommt_mit_200_statt_206()
    {
        var datei = Datei()[..500_000];
        using var c = new OctoPrintClient("octopi.local", "k", new Pi(datei, false));
        Assert.NotEqual(TimeSpan.FromHours(6), await new Restzeit().SchaetzenAsync(c, Status(1200, datei.Length / 2)));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("\n", true)]
    public async Task Sonst_gilt_die_Schaetzung_von_OctoPrint(string zusatz, bool teilabrufe)
    {
        var datei = Datei(zusatz);
        var pi = new Pi(datei, teilabrufe);
        using var c = new OctoPrintClient("octopi.local", "k", pi);
        var r = new Restzeit();
        for (int i = 0; i < 10; i++) Assert.Equal(TimeSpan.FromHours(6), await r.SchaetzenAsync(c, Status(5000 + i * 1000, datei.Length / 2)));
        Assert.InRange(pi.Abrufe, 2, 4);
    }
}
