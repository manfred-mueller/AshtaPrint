using System.Text;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public class RestzeitTests
{
    static readonly DateTime Jetzt = new(2026, 12, 31, 15, 23, 40);

    static Task<Zeitplan?> Plan(string t) => Zeitplan.LesenAsync(new MemoryStream(Encoding.ASCII.GetBytes(t)));

    [Fact]
    public async Task Zeitplan_zwischen_zwei_Schichten()
    {
        const string t = ";TIME:300\r\nG1\r\n;TIME_ELAPSED:100.5\r\nG1 X1\r\nG1 X2\r\n;TIME_ELAPSED:200.5\r\nG1\r\n";
        var p = (await Plan(t))!;
        int eins = t.IndexOf("G1 X1"), zwei = t.LastIndexOf("G1");
        Assert.Equal(300, p.Gesamt);
        Assert.Equal(0, p.Bis(0));
        Assert.Equal(100.5, p.Bis(eins));
        Assert.InRange(p.Bis(eins + 7), 110, 190);
        Assert.Equal(200.5, p.Bis(zwei));
        Assert.Equal(200.5, p.Bis(t.Length));
        Assert.Null(await Plan(";TIME:300\nG1 X1\n"));
        Assert.Null(await Plan(""));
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

    /// <summary>
    /// Schichtenden (Byte, Sekunden) aus einer echten Schublade von Cura: unten lange Schichten mit wenig Text, oben umgekehrt.
    /// Nach der Dateigröße gerechnet, wie bei OctoPrint, kommt hier zur Halbzeit ein stundenlanger Fehler heraus.
    /// </summary>
    static readonly (int Ort, int Zeit)[] Schublade =
    [
        (40963, 2740), (77058, 5422), (113036, 8183), (146489, 10832), (179848, 13558), (213090, 16207), (246641, 18857), (279874, 21585),
        (308753, 22632), (334381, 23563), (360028, 24493), (388030, 25424), (421364, 26432), (469215, 27401), (551426, 28415), (660871, 29455),
        (759125, 30478), (854531, 31499), (934400, 32573), (1007186, 33540), (1080435, 34506), (1154522, 35470), (1228557, 36433), (1304746, 37395),
    ];

    [Fact]
    public async Task Ungleiche_Schichten_verschieben_die_Fertigzeit_nicht()
    {
        var b = new StringBuilder(";TIME:37395\n");
        foreach (var (ort, zeit) in Schublade)
        {
            var marke = $"\n;TIME_ELAPSED:{zeit}.0\n";
            b.Append('x', ort - b.Length - marke.Length).Append(marke);
        }
        var p = (await Plan(b.ToString()))!;
        // Der Drucker hält Curas Plan ein und hat vorher sieben Minuten geheizt.
        const double heizen = 7 * 60;
        double nachGroesse = 0;
        for (int stelle = 20_000; stelle < 1_304_746; stelle += 10_000)
        {
            double wahr = 37395 - p.Bis(stelle), gedruckt = p.Bis(stelle) + heizen;
            Assert.InRange(Restzeit.Rest(p.Gesamt, p.Bis(stelle), gedruckt).TotalSeconds - wahr, -60, 20 * 60);
            nachGroesse = Math.Max(nachGroesse, gedruckt * (1_304_746 - stelle) / stelle - wahr);
        }
        Assert.True(nachGroesse > 2 * 3600);
    }

    /// <summary>Wie OctoPrint 2.0: Teilabrufe werden übergangen, es kommt immer die ganze Datei mit 200.</summary>
    sealed class Pi(string datei, long? groesse = null, int fehler = 0) : HttpMessageHandler
    {
        public int Abrufe;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            if (r.RequestUri!.AbsolutePath.StartsWith("/api/"))
                return Task.FromResult(new HttpResponseMessage { Content = new StringContent($$"""{"size":{{groesse ?? datei.Length}},"refs":{"download":"/downloads/files/local/a.gcode"} }""") });
            Abrufe++;
            if (Abrufe <= fehler) throw new HttpRequestException("weg");
            return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(Encoding.ASCII.GetBytes(datei)) });
        }
    }

    static DruckStatus Status(double gedruckt, long stelle, string zustand = "Printing") => new(zustand, 215, 215, 60, 60, "a.gcode", "local", "a.gcode", 44, TimeSpan.FromHours(6), null, TimeSpan.FromSeconds(gedruckt), stelle);

    static string Datei(bool cura = true)
    {
        var s = new StringBuilder(";FLAVOR:Marlin\n;TIME:10000\n");
        for (int i = 1; i <= 100; i++) s.Append($";LAYER:{i - 1}\n").Append('x', 5000).Append(cura ? $"\n;TIME_ELAPSED:{i * 100}.0\n" : "\n");
        return s.ToString();
    }

    static async Task Fertig(Restzeit r) { try { await r.Laden!; } catch { } }

    [Fact]
    public async Task Liest_die_Datei_einmal_je_Druck()
    {
        var datei = Datei();
        var pi = new Pi(datei);
        using var c = new OctoPrintClient("octopi.local", "k", pi);
        var r = new Restzeit();
        r.Schaetzen(c, Status(5000, datei.Length / 2));
        await Fertig(r);
        for (int i = 0; i < 20; i++) Assert.Equal(5000, r.Schaetzen(c, Status(5000 + i, datei.Length / 2))!.Value.TotalSeconds, 100d);
        Assert.Equal(1, pi.Abrufe);
        r.Schaetzen(c, Status(6000, 0, "Operational"));   // Druck vorbei, danach ein neuer
        r.Schaetzen(c, Status(10, 100));
        await Fertig(r);
        Assert.Equal(2, pi.Abrufe);
    }

    [Theory]
    [InlineData(false, null, 0, 1)]              // nicht aus Cura
    [InlineData(true, 60 * 1024 * 1024, 0, 0)]   // zu groß
    [InlineData(true, null, 99, 3)]              // nicht zu bekommen
    public async Task Sonst_gilt_die_Schaetzung_von_OctoPrint(bool cura, int? groesse, int fehler, int abrufe)
    {
        var pi = new Pi(Datei(cura), groesse, fehler);
        using var c = new OctoPrintClient("octopi.local", "k", pi);
        var r = new Restzeit();
        for (int i = 0; i < 6; i++) { r.Schaetzen(c, Status(5000 + i, 250_000)); await Fertig(r); }
        Assert.Equal(TimeSpan.FromHours(6), r.Schaetzen(c, Status(5010, 250_000)));
        Assert.Equal(abrufe, pi.Abrufe);
    }

    [Fact]
    public async Task Nach_einem_Aussetzer_klappt_es_noch()
    {
        var pi = new Pi(Datei(), null, 1);
        using var c = new OctoPrintClient("octopi.local", "k", pi);
        var r = new Restzeit();
        for (int i = 0; i < 2; i++) { r.Schaetzen(c, Status(5000 + i, 250_000)); await Fertig(r); }
        Assert.InRange(r.Schaetzen(c, Status(5002, 250_000))!.Value.TotalSeconds, 4800, 5200);
    }
}
