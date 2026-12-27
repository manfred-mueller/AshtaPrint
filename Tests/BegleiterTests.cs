using System.Net;
using System.Text;
using System.Text.Json;
using AshtaPrint.Kern;
using Xunit;

public class StartcheckTests
{
    [Fact]
    public void Filamentbedarf_und_Rolle()
    {
        // 335 m PLA mit 1,75 mm sind eine 1-kg-Rolle.
        Assert.Equal(1000, Startcheck.Gramm(335, "PLA")!.Value, 5.0);
        Assert.Equal(1.27, Startcheck.Dichte("Mein PETG blau"));
        Assert.Null(Startcheck.Gramm(10, "Nylon"));

        // 33,5 m PLA sind rund 100 g.
        Assert.Equal(Stufe.Ok, Startcheck.Rolle(33.5, "PLA", 400, 250).Stufe);
        Assert.StartsWith("Das wird sehr knapp", Startcheck.Rolle(33.5, "PLA", 355, 250).Titel);
        Assert.StartsWith("Das reicht nicht", Startcheck.Rolle(33.5, "PLA", 300, 250).Titel);
        Assert.Equal("Das Gewicht passt nicht", Startcheck.Rolle(33.5, "PLA", 200, 250).Titel);
        Assert.Equal(Stufe.Hinweis, Startcheck.Rolle(33.5, "PLA", null, 250).Stufe);
        Assert.Equal(Stufe.Hinweis, Startcheck.Rolle(33.5, "Nylon", 400, 250).Stufe);
        Assert.Equal(Stufe.Hinweis, Startcheck.Rolle(null, "PLA", 400, 250).Stufe);
    }

    [Fact]
    public void Fertigzeit()
    {
        var jetzt = new DateTime(2026, 12, 27, 22, 0, 0);
        Assert.Contains("heute um 23:30 Uhr", Startcheck.Fertig(jetzt, TimeSpan.FromMinutes(90)));
        Assert.Contains("morgen um 12:27 Uhr", Startcheck.Fertig(jetzt, new TimeSpan(14, 27, 0)));
        Assert.Contains("am Dienstag, 29.12. um 01:00 Uhr", Startcheck.Fertig(jetzt, TimeSpan.FromHours(27)));
        Assert.Equal("Die Datei nennt keine Druckzeit.", Startcheck.Fertig(jetzt, null));
    }
}

public sealed class TagebuchTests : IDisposable
{
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "ashta-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_ordner)) Directory.Delete(_ordner, true); }

    static Eintrag E(int tag, Ergebnis r, string notiz = "", string filament = "PETG") => new()
    { Zeit = new(2026, 12, tag), Datei = "geheim.gcode", Drucker = "Ender-3 Pro", Filament = filament, Einstellungen = ["Düse: 225 °C"], Ergebnis = r, Notiz = notiz };

    [Fact]
    public void Speichern_laden_aendern_loeschen()
    {
        var t = new Tagebuch(_ordner);
        t.Laden();
        var a = E(1, Ergebnis.Offen);
        t.Speichern(a, [1, 2, 3]);
        t.Speichern(E(2, Ergebnis.Gut, "Schön"));
        t.Speichern(t.Eintraege.Single(x => x.Id == a.Id) with { Ergebnis = Ergebnis.Misslungen });

        var neu = new Tagebuch(_ordner);
        neu.Laden();
        Assert.Equal([Ergebnis.Gut, Ergebnis.Misslungen], neu.Eintraege.Select(x => x.Ergebnis));
        Assert.Equal([1, 2, 3], neu.Foto(neu.Eintraege[1]));
        neu.Loeschen(neu.Eintraege[1]);
        Assert.Single(neu.Eintraege);
        Assert.Single(Directory.GetFiles(_ordner));
    }

    [Fact]
    public void Beschaedigte_Datei_wird_nicht_ueberschrieben()
    {
        Directory.CreateDirectory(_ordner);
        var datei = Path.Combine(_ordner, "tagebuch.json");
        File.WriteAllText(datei, "[{kaputt");
        var t = new Tagebuch(_ordner);
        Assert.ThrowsAny<JsonException>(t.Laden);
        Assert.Throws<IOException>(() => t.Speichern(E(1, Ergebnis.Gut)));
        Assert.Equal("[{kaputt", File.ReadAllText(datei));
    }

    [Fact]
    public void Erfahrungen_nur_bewertet_und_passend()
    {
        var t = new Tagebuch(_ordner);
        t.Laden();
        Assert.Equal("", t.Erfahrungen("PETG", "Ender-3 Pro"));
        t.Speichern(E(1, Ergebnis.Offen, "offen"));
        t.Speichern(E(2, Ergebnis.Gut, "kaum\nFäden"));
        t.Speichern(E(3, Ergebnis.Misslungen, "PLA-Notiz", "PLA"));
        for (int i = 4; i < 10; i++) t.Speichern(E(i, Ergebnis.Brauchbar, "nr" + i));
        var alle = t.Erfahrungen("PETG", "Ender-3 Pro", 10);
        Assert.Contains("- Ergebnis gut: Düse: 225 °C. Notiz: kaum Fäden", alle);
        Assert.DoesNotContain("offen", alle);
        Assert.DoesNotContain("PLA", alle);
        Assert.DoesNotContain("geheim", alle);
        Assert.Equal(6, t.Erfahrungen("PETG", "Ender-3 Pro").Split('\n').Length);

        var frage = KiTexte.Baue("Hallo", Filament.Vorgaben()[0], Drucker.Ender3Pro, null, alle);
        Assert.Contains("Frühere Drucke", frage);
        Assert.EndsWith("Die Einstellungen dieses Drucks sind nicht bekannt.", frage);
    }
}

public class KameraTests
{
    static readonly Uri Pi = new("http://octopi.local/");
    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1];

    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        public List<(string Adresse, bool Schluessel)> Anfragen { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        { Anfragen.Add((r.RequestUri!.ToString(), r.Headers.Authorization is not null)); return Task.FromResult(f(r)); }
    }

    const string OctoPi = """
        {"webcam":{"snapshotWebcam":"classic","defaultWebcam":"classic","flipH":false,"webcams":[
          {"name":"andere","flipH":false,"flipV":false,"rotate90":false,"compat":null},
          {"name":"classic","flipH":true,"flipV":true,"rotate90":true,"compat":{"stream":"/webcam/?action=stream","snapshot":"http://127.0.0.1:8080/?action=snapshot"}}]}}
        """;

    [Fact]
    public void Adresse_des_Pi_wird_vom_PC_aus_erreichbar()
    {
        using var d = JsonDocument.Parse(OctoPi);
        var k = Kamera.Aus(d.RootElement.GetProperty("webcam"), Pi);
        Assert.True(k is { SpiegelnH: true, SpiegelnV: true, Drehen90: true });
        Assert.Equal(["http://octopi.local/webcam/?action=snapshot", "http://octopi.local:8080/?action=snapshot"], k.Adressen.Select(a => a.ToString()));
    }

    [Fact]
    public void Andere_Adressen()
    {
        Assert.Equal("http://kamera:81/bild.jpg", Kamera.Kandidaten(Pi, "http://kamera:81/bild.jpg", null)[0].ToString());
        Assert.Equal("http://localhost:8080/?action=snapshot", Kamera.Kandidaten(new("http://localhost:5000/"), "http://localhost:8080/?action=snapshot", null)[0].ToString());
        Assert.Equal("http://octopi.local/webcam/snapshot", Kamera.Kandidaten(Pi, "http://127.0.0.1:8080/snapshot", null)[0].ToString());
        Assert.Equal(["http://octopi.local/webcam/?action=snapshot"], Kamera.Kandidaten(Pi, "file:///etc/passwd", "").Select(a => a.ToString()));
    }

    [Fact]
    public void Aeltere_Version_ohne_Kameraliste()
    {
        using var d = JsonDocument.Parse("""{"snapshotUrl":"http://127.0.0.1:8080/?action=snapshot","flipH":true,"flipV":false,"rotate90":false}""");
        var k = Kamera.Aus(d.RootElement, Pi);
        Assert.True(k is { SpiegelnH: true, SpiegelnV: false });
        Assert.Equal("http://octopi.local/webcam/?action=snapshot", k.Adressen[0].ToString());
    }

    [Fact]
    public async Task Bild_ohne_Schluessel_und_mit_zweitem_Versuch()
    {
        var h = new Fake(r => r.RequestUri!.AbsolutePath == "/api/settings"
            ? new(HttpStatusCode.OK) { Content = new StringContent(OctoPi, Encoding.UTF8, "application/json") }
            : r.RequestUri.Port == 80 ? new(HttpStatusCode.OK) { Content = new StringContent("<html>") }
            : new(HttpStatusCode.OK) { Content = new ByteArrayContent(Jpeg) });
        using var c = new OctoPrintClient("octopi.local", "geheim", h);
        Assert.Equal(Jpeg, (await c.KamerabildAsync()).Bild);
        Assert.Equal([true, false, false], h.Anfragen.Select(a => a.Schluessel));
    }

    [Fact]
    public async Task Ohne_Kamera_kommt_eine_klare_Meldung()
    {
        var h = new Fake(r => r.RequestUri!.AbsolutePath == "/api/settings"
            ? new(HttpStatusCode.OK) { Content = new StringContent(OctoPi, Encoding.UTF8, "application/json") }
            : new(HttpStatusCode.ServiceUnavailable));
        using var c = new OctoPrintClient("octopi.local", "geheim", h);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => c.KamerabildAsync());
        Assert.Contains("Antwort 503", ex.Message);
    }
}
