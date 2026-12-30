using System.Net;
using System.Text;
using AshtaPrint.Kern;
using Xunit;

public class AusschaltenTests
{
    /// <summary>Nachgestellter Pi samt Drucker und Shelly. Eine Runde Warten kühlt die Düse um 40 °C.</summary>
    sealed class Welt : HttpMessageHandler
    {
        public double Duese = 200, Soll = 200;
        public bool Druckt, Verbunden = true, PiAn = true, PiGehorcht = true, RechtSystem = true, ShellyDa = true, HeizerGehorcht = true;
        public string Id = "shelly-1";
        public Action? NachRunde;
        public Dictionary<int, bool> Dosen = new() { [0] = true, [1] = true, [2] = true, [3] = true };
        public List<string> Befehle = [];
        public List<string> Meldungen = [];
        public TimeSpan Gewartet;
        private int _seitAus = -1;

        static HttpResponseMessage Json(string s, HttpStatusCode c = HttpStatusCode.OK) => new(c) { Content = new StringContent(s, Encoding.UTF8, "application/json") };
        static string J(bool b) => b ? "true" : "false";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var u = r.RequestUri!;
            if (r.Method == HttpMethod.Post) Befehle.Add(u.AbsolutePath + " " + (r.Content is null ? "" : await r.Content.ReadAsStringAsync(ct)));
            if (u.Host == "shelly")
            {
                if (!ShellyDa) throw new HttpRequestException("weg");
                if (u.AbsolutePath == "/shelly") return Json($$"""{"id":"{{Id}}","gen":4,"auth_en":false}""");
                if (u.AbsolutePath == "/rpc/Shelly.GetConfig") return Json("""{"sys":{},"switch:0":{"id":0,"name":"Pi"},"switch:1":{"id":1,"name":null}}""");
                if (u.AbsolutePath == "/rpc/Shelly.GetStatus") return Json("{" + string.Join(",", Dosen.Select(d => $"\"switch:{d.Key}\":{{\"output\":{J(d.Value)}}}")) + "}");
                int id = int.Parse(u.Query.Split("id=")[1].Split('&')[0]);
                if (u.AbsolutePath == "/rpc/Switch.Set") { Assert.EndsWith("&on=false", u.Query); Befehle.Add("aus " + id); Dosen[id] = false; return Json("""{"was_on":true}"""); }
                return Json($$"""{"output":{{J(Dosen[id])}} }""");
            }
            if (!PiAn) throw new HttpRequestException("weg");
            switch (u.AbsolutePath)
            {
                case "/api/system/commands/core": return RechtSystem ? Json("""[{"action":"shutdown"},{"action":"reboot"}]""") : Json("{}", HttpStatusCode.Forbidden);
                case "/api/printer":
                    return Verbunden ? Json($$"""{"state":{"text":"x","flags":{"operational":true,"ready":{{J(!Druckt)}},"printing":{{J(Druckt)}} } },"temperature":{"tool0":{"actual":{{(int)Duese}},"target":{{(int)Soll}} },"bed":{"actual":60,"target":{{(Soll > 0 ? 60 : 0)}} } } }""") : Json("{}", HttpStatusCode.Conflict);
                case "/api/printer/tool": if (HeizerGehorcht) Soll = 0; return new(HttpStatusCode.NoContent);
                case "/api/printer/bed": return new(HttpStatusCode.NoContent);
                case "/api/system/commands/core/shutdown": _seitAus = 0; return new(HttpStatusCode.NoContent);
            }
            return new(HttpStatusCode.NotFound);
        }

        public async Task<string> Lauf(int[]? dosen = null, bool mitShelly = true, bool ohneDrucker = false)
        {
            using var pi = new OctoPrintClient("octopi.local", "k", this);
            using var s = new Shelly("shelly", "", this);
            var a = new Ausschalter(pi, mitShelly ? s : null, "shelly-1", dosen ?? [0, 2], _ => Task.FromResult(PiAn))
            {
                Warte = (t, _) =>
                {
                    Gewartet += t;
                    if (Soll == 0) Duese = Math.Max(20, Duese - 40);
                    if (_seitAus >= 0 && ++_seitAus == 3 && PiGehorcht) PiAn = false;
                    NachRunde?.Invoke();
                    return Task.CompletedTask;
                },
            };
            return await a.LaufenAsync(Meldungen.Add, ohneDrucker);
        }

        public async Task Angehalten(string grund, Func<Task<string>>? lauf = null)
        {
            var ex = await Assert.ThrowsAsync<AusschaltenAngehalten>(lauf ?? (() => Lauf()));
            Assert.Contains(grund, ex.Message);
            Assert.DoesNotContain(Befehle, b => b.StartsWith("aus "));
        }
        public bool Heruntergefahren => Befehle.Any(b => b.Contains("shutdown"));
    }

    [Fact]
    public async Task Alles_der_Reihe_nach()
    {
        var w = new Welt();
        Assert.StartsWith("Fertig", await w.Lauf());
        Assert.Equal(["/api/printer/tool {\"command\":\"target\",\"targets\":{\"tool0\":0}}", "/api/printer/bed {\"command\":\"target\",\"target\":0}",
            "/api/system/commands/core/shutdown ", "aus 0", "aus 2"], w.Befehle);
        Assert.Equal([false, true, false, true], w.Dosen.Values);
        Assert.True(w.Duese < 50);
        Assert.True(w.Gewartet >= TimeSpan.FromSeconds(50));
    }

    [Fact]
    public async Task Im_Zweifel_bleibt_alles_an()
    {
        var w = new Welt { Druckt = true };
        await w.Angehalten("ein Druck");
        Assert.Empty(w.Befehle);

        w = new Welt { Verbunden = false };
        await w.Angehalten("nicht mit dem Drucker verbunden");
        Assert.Empty(w.Befehle);

        w = new Welt { RechtSystem = false };
        await w.Angehalten("Recht „System“");
        Assert.Empty(w.Befehle);

        w = new Welt { Id = "shelly-fremd" };
        await w.Angehalten("andere Shelly");
        Assert.Empty(w.Befehle);

        w = new Welt();
        await w.Angehalten("gibt es an dieser Shelly nicht", () => w.Lauf([7]));
        Assert.Empty(w.Befehle);
    }

    [Fact]
    public async Task Beim_Abkuehlen_kommt_etwas_dazwischen()
    {
        var w = new Welt();
        w.NachRunde = () => w.Druckt = true;
        await w.Angehalten("ein Druck");
        Assert.False(w.Heruntergefahren);

        w = new Welt { HeizerGehorcht = false };
        await w.Angehalten("Heizung ist wieder an");
        Assert.False(w.Heruntergefahren);
    }

    [Fact]
    public async Task Pi_verschwindet_nicht()
    {
        var w = new Welt { PiGehorcht = false };
        await w.Angehalten("nicht sicher, dass der Pi");
        Assert.True(w.Heruntergefahren);
    }

    [Fact]
    public async Task Netz_am_PC_faellt_aus()
    {
        // Pi und Shelly sind zugleich weg: Das spricht für das Netz, nicht für einen ausgeschalteten Pi.
        var w = new Welt();
        w.NachRunde = () => { if (w.Heruntergefahren) w.ShellyDa = false; };
        await w.Angehalten("nicht sicher, dass der Pi");
    }

    [Fact]
    public async Task Pi_startet_nur_neu()
    {
        var w = new Welt();
        int weg = 0;
        w.NachRunde = () => { if (!w.PiAn && ++weg == 6) w.PiAn = true; };
        await w.Angehalten("antwortet wieder");
    }

    [Fact]
    public async Task Ohne_Shelly_und_ohne_Drucker()
    {
        var w = new Welt { Verbunden = false };
        Assert.Contains("Pi antwortet nicht mehr", await w.Lauf(mitShelly: false, ohneDrucker: true));
        Assert.All(w.Dosen.Values, Assert.True);
    }

    [Fact]
    public async Task Steckdosen_lesen()
    {
        using var s = new Shelly("shelly", "", new Welt());
        Assert.Equal(["Pi (an)", "Steckdose 2 (an)", "Steckdose 3 (an)", "Steckdose 4 (an)"], (await s.SteckdosenAsync()).Select(d => d.ToString()));
        Assert.Equal("http://192.168.178.70/", Shelly.Adresse(" 192.168.178.70/#/home ").ToString());
        Assert.Throws<ArgumentException>(() => Shelly.Adresse("http://admin:x@192.168.178.70"));
    }

    [Theory]
    [InlineData("Printing", 40.0, Druckende.Lage.Laeuft)]
    [InlineData("Finishing", 100.0, Druckende.Lage.Laeuft)]
    [InlineData("Paused", 40.0, Druckende.Lage.Laeuft)]
    [InlineData("Cancelling", 40.0, Druckende.Lage.Laeuft)]
    [InlineData("Operational", 100.0, Druckende.Lage.Fertig)]
    [InlineData("Operational", 40.0, Druckende.Lage.Gescheitert)]
    [InlineData("Operational", null, Druckende.Lage.Gescheitert)]
    [InlineData("Offline after error", 100.0, Druckende.Lage.Gescheitert)]
    public void Ende_des_Drucks(string zustand, double? prozent, Druckende.Lage lage) =>
        Assert.Equal(lage, Druckende.Von(new(zustand, null, null, null, null, null, null, null, prozent, null, null)));
}
