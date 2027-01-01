using System.Net;
using System.Text;
using System.Text.Json;
using AshtaPrint.Kern;
using Xunit;

public class KiTests
{
    static readonly Filament Petg = Filament.Vorgaben()[0];
    static readonly KiAntwort Leer = new("x", "", KiTexte.Duese, null, [], [], []);

    sealed class Fake(HttpStatusCode code, string antwort) : HttpMessageHandler
    {
        public HttpRequestMessage? Anfrage; public string Koerper = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Anfrage = r; Koerper = await r.Content!.ReadAsStringAsync(ct);
            return new(code) { Content = new StringContent(antwort, Encoding.UTF8, "application/json") };
        }
    }
    static string Huelle(string inhalt, string status = "completed") => JsonSerializer.Serialize(new
    {
        id = "i", status,
        steps = new object[] { new { type = "thought", signature = "abc" }, new { type = "model_output", content = new[] { new { type = "text", text = inhalt } } } },
    });
    const string Gut = """{"sicher":["Feine Fäden"],"vielleicht":[],"nicht_erkennbar":["Unterseite"],"vorschlag":"Düse auf 225 °C senken.","begruendung":"Weniger Fäden.","einstellung":"Düsentemperatur","neuer_wert":225}""";

    [Fact]
    public async Task Anfrage_und_Antwort()
    {
        var h = new Fake(HttpStatusCode.OK, Huelle(Gut));
        using var g = new GeminiAnbieter("geheim", handler: h);
        var a = await g.FragenAsync(new("Frage", [1, 2, 3]));
        Assert.Equal(225, a.NeuerWert);
        Assert.Equal("Feine Fäden", Assert.Single(a.Sicher));
        Assert.Equal("geheim", Assert.Single(h.Anfrage!.Headers.GetValues("x-goog-api-key")));
        Assert.DoesNotContain("geheim", h.Anfrage.RequestUri!.ToString());
        Assert.DoesNotContain("geheim", h.Koerper);
        using var k = JsonDocument.Parse(h.Koerper);
        Assert.False(k.RootElement.GetProperty("store").GetBoolean());
        var bild = k.RootElement.GetProperty("input")[1];
        Assert.Equal("image", bild.GetProperty("type").GetString());
        Assert.Equal("AQID", bild.GetProperty("data").GetString());
        Assert.Equal("enum", k.RootElement.GetProperty("response_format").GetProperty("schema").GetProperty("properties").GetProperty("einstellung").EnumerateObject().Last().Name);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """[{"error":{"message":"API key not valid. Please pass a valid API key."}}]""", "lehnt den Schlüssel ab")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":{"message":"quota"}}""", "Kontingent")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "<html>", "Störung")]
    [InlineData(HttpStatusCode.NotFound, """{"error":{"message":"model not found"}}""", "kennt das KI-Modell nicht mehr")]
    [InlineData(HttpStatusCode.OK, "kein json", "nicht lesbar")]
    [InlineData(HttpStatusCode.OK, "{}", "nicht lesbar")]
    public async Task Fehler_sind_verstaendlich(HttpStatusCode code, string text, string erwartet)
    {
        using var g = new GeminiAnbieter("k", handler: new Fake(code, text));
        Assert.Contains(erwartet, (await Assert.ThrowsAsync<KiFehler>(() => g.FragenAsync(new("F", null)))).Message);
    }

    [Fact]
    public async Task Abgeschnittene_Antwort_wird_nicht_angezeigt()
    {
        using var g = new GeminiAnbieter("k", handler: new Fake(HttpStatusCode.OK, Huelle("{\"sicher\":[", "incomplete")));
        Assert.Contains("vollständige", (await Assert.ThrowsAsync<KiFehler>(() => g.FragenAsync(new("F", null)))).Message);
    }

    [Fact]
    public void Feste_Grenzen_pruefen_den_Vorschlag()
    {
        var d = Drucker.Ender3Pro;
        Assert.Null(KiTexte.Warnung(Leer with { NeuerWert = 225 }, Petg, d));
        Assert.Null(KiTexte.Warnung(Leer, Petg, d));
        Assert.Contains("240", KiTexte.Warnung(Leer with { NeuerWert = 260 }, Petg, d));
        Assert.Contains("außerhalb", KiTexte.Warnung(Leer with { NeuerWert = 200 }, Petg, d));
        Assert.Contains("Bett", KiTexte.Warnung(Leer with { Einstellung = KiTexte.Bett, NeuerWert = 110 }, Petg, d));
    }

    [Fact]
    public async Task Kuehlere_Duese_bei_Bruch_warnt()
    {
        var g = await GcodeInfo.LesenAsync(new MemoryStream(Encoding.UTF8.GetBytes("M109 S225\n;LAYER:0\n")));
        var kuehler = Leer with { NeuerWert = 220 };
        var d = Drucker.Ender3Pro;
        Assert.Contains("Bruch", KiTexte.Warnung(kuehler, Petg, d, "Der Schornstein ist abgebrochen", g));
        Assert.Contains("Bruch", KiTexte.Warnung(Leer, Petg, d, "Der Schornstein ist abgebrochen"));
        Assert.Null(KiTexte.Warnung(kuehler, Petg, d, "Es zieht Fäden", g));
        Assert.Null(KiTexte.Warnung(Leer with { NeuerWert = 235 }, Petg, d, "Der Schornstein ist abgebrochen", g));
        Assert.Null(KiTexte.Warnung(Leer with { Einstellung = "Wandzahl", NeuerWert = 4 }, Petg, d, "Der Schornstein ist abgebrochen", g));
    }

    [Fact]
    public async Task Text_enthaelt_die_Einstellungen()
    {
        await using var f = File.OpenRead("Daten/Benchy_kurz.gcode");
        var t = KiTexte.Baue("", Petg, Drucker.Ender3Pro, await GcodeInfo.LesenAsync(f));
        Assert.StartsWith(KiTexte.FrageStandard, t);
        Assert.Contains("- Düse: 230 °C", t);
        Assert.Contains("- Schichthöhe: 0,2 mm", t);
        Assert.Contains("- Drucktempo: 40 mm/s", t);
        Assert.Contains("nicht bekannt", KiTexte.Baue("Hallo", Petg, Drucker.Ender3Pro, null));
    }

    [Fact]
    public void Zustand_auf_Deutsch()
    {
        var s = new DruckStatus("Printing", null, null, null, null, null, null, null, null, null, null);
        Assert.Equal("Druckt", s.ZustandDeutsch);
        Assert.Equal("Etwas Neues", (s with { Zustand = "Etwas Neues" }).ZustandDeutsch);
    }

    [Fact]
    public async Task Bruch_aus_der_KI_Antwort_warnt_auch_ohne_Text()
    {
        var json = """{"sicher":[],"vielleicht":[],"nicht_erkennbar":[],"vorschlag":"Kühler drucken.","begruendung":"","nachteil":"Schichten haften schlechter.","bruch":true,"einstellung":"Düsentemperatur","neuer_wert":225}""";
        using var g = new GeminiAnbieter("k", handler: new Fake(HttpStatusCode.OK, Huelle(json)));
        var a = await g.FragenAsync(new("F", null));
        Assert.True(a.Bruch);
        Assert.Equal("Schichten haften schlechter.", a.Nachteil);
        Assert.Contains("Bruch", KiTexte.Warnung(a, Petg, Drucker.Ender3Pro));
        Assert.Null(KiTexte.Warnung(a with { Bruch = false }, Petg, Drucker.Ender3Pro));
    }

    [Fact]
    public void Dateiliste_vom_Handy()
    {
        var d = new byte[4 + 2 * 592];
        d[0] = 2;
        Encoding.Unicode.GetBytes("20261227_105154.jpg").CopyTo(d, 4 + 72);
        Encoding.Unicode.GetBytes("Zweites.jpg").CopyTo(d, 4 + 592 + 72);
        Assert.Equal(["20261227_105154.jpg", "Zweites.jpg"], AblageListe.Namen(d));
        d[0] = 200;   // falsche Anzahl darf nicht über das Ende lesen
        Assert.Equal(2, AblageListe.Namen(d).Count);
        Assert.Empty(AblageListe.Namen([1]));
    }
}
