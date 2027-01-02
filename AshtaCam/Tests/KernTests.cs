using System.Net;
using System.Text;
using AshtaCam.Kern;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaCam.Tests;

public class KernTests
{
    [Fact]
    public void Kameraantwort_mit_Komma_am_Ende_wird_gelesen() =>
        Assert.Equal("yes", YiHack.Zerlegen("{\n\"LED\":\"yes\",\n\"IR\":\"no\",\n}\n")["LED"]);

    [Fact]
    public void Sonderzeichen_in_einem_Wert_stoeren_die_anderen_nicht()
    {
        var w = YiHack.Zerlegen("{\n\"name\":\"yi-hack-mstar\",\n\"serial_number\":\"a\u0001\"b\",\n\"wlan_essid\":\"x\\y\",\n\"uptime\":\"12.5\"\n}");
        Assert.True(YiHack.IstYiHack(w));
        Assert.Equal("12.5", w["uptime"]);
    }

    [Theory, InlineData(""), InlineData("<html>"), InlineData("[1]")]
    public void Unverstaendliche_Antwort_gibt_eine_Meldung(string t) => Assert.Throws<Meldung>(() => YiHack.Zerlegen(t));

    [Fact]
    public void Einrichtung_setzt_nur_was_angehakt_ist()
    {
        Assert.Equal(new Dictionary<string, string> { ["TELNETD"] = "no", ["FTPD"] = "no" }, new Einrichtung(null, null, null, null, null, false).Werte());
        // Ohne Cloud muss die Uhr aus dem Internet kommen.
        Assert.Equal(new Dictionary<string, string> { ["DISABLE_CLOUD"] = "yes", ["NTPD"] = "yes" }, new Einrichtung(null, false, null, null, null, null).Werte());
    }

    [Theory, InlineData("admin", "ä"), InlineData("admin", "a b"), InlineData("admin", "$(x)"), InlineData("admin", null), InlineData("", "x"), InlineData("a\n", "x")]
    public void Unsichere_Anmeldung_wird_abgelehnt(string? b, string? p) => Assert.Throws<Meldung>(() => new Einrichtung(null, null, null, b, p, null).Werte());

    [Fact]
    public void Nichts_angehakt_wird_abgelehnt() => Assert.Throws<Meldung>(() => new Einrichtung(null, null, null, null, null, null).Werte());

    [Fact]
    public void Livebild_trennt_Zugang_ab_und_setzt_ihn_sicher_ein()
    {
        var (a, z) = Adressen.Livebild("rtsp://me:p%40ss@192.168.178.60:554/live?x=1#timeout=5");
        Assert.Equal("rtsp://192.168.178.60:554/live?x=1", a);
        Assert.Equal(new Zugang("me", "p@ss"), z);
        Assert.Equal("rtsp://me:p%40ss@192.168.178.60:554/live?x=1", Adressen.MitZugang(a, z!));
    }

    [Theory, InlineData("exec:calc"), InlineData("file:///c:/x"), InlineData("192.168.1.1")]
    public void Andere_Quellen_sind_kein_Livebild(string t) => Assert.Throws<Meldung>(() => Adressen.Livebild(t));

    [Theory, InlineData("192.168.178.60", "192.168.178.60"), InlineData(" http://cam4/index.html ", "cam4"), InlineData("cam4:8080", "cam4:8080")]
    public void Rechner_wird_herausgeloest(string ein, string aus) => Assert.Equal(aus, Adressen.Rechner(ein));

    [Theory, InlineData("rtsp://cam4"), InlineData("a b"), InlineData("http://x:y@cam4")]
    public void Ungueltiger_Rechner_wird_abgelehnt(string t) => Assert.Throws<Meldung>(() => Adressen.Rechner(t));

    [Fact]
    public void Onvif_Antwort_zaehlt_nur_vom_Absender()
    {
        const string x = "<e><Scopes>onvif://www.onvif.org/name/E1%20Pro</Scopes><XAddrs>http://192.168.1.9/x http://192.168.1.5:8000/onvif/device_service</XAddrs></e>";
        Assert.Equal(new Fund(Art.netz, "E1 Pro", "192.168.1.5", "http://192.168.1.5:8000/onvif/device_service", true), Suche.Lesen(x, "192.168.1.5"));
        Assert.Null(Suche.Lesen(x, "192.168.1.6"));
        Assert.Null(Suche.Lesen("kaputt", "192.168.1.6"));
    }

    [Fact]
    public async Task Bereiche_kommen_einmal_aus_AshtaPrint()
    {
        var d = Directory.CreateTempSubdirectory();
        try
        {
            var datei = Path.Combine(d.FullName, "einstellungen.json");
            File.WriteAllText(datei, """
                {"Adresse":"http://octopi.local","WeitereKameras":[
                 {"Name":"Oben","Livebild":"rtsp://192.168.178.61/ch0_0.h264","Drehung":2,"Zuschnitt":{"X":0.1,"Y":0,"Breite":0.5,"Hoehe":1},"Verdeckt":[{"X":0,"Y":0,"Breite":0.2,"Hoehe":0.1}]},
                 {"Name":"Nur Einzelbild","Adresse":"http://192.168.178.62/bild.jpg","Zuschnitt":{"X":0,"Y":0,"Breite":0.5,"Hoehe":0.25}},
                 {"Name":"Kanal 1","Livebild":"rtsp://192.168.178.63/1","Drehung":1},{"Name":"Kanal 2","Livebild":"rtsp://192.168.178.63/2","Drehung":3},
                 {"Name":"Unverändert","Livebild":"rtsp://192.168.178.64/x"}]}
                """);
            var ablage = new Ablage(Path.Combine(d.FullName, "kameras.json"));
            ablage.Aendern(_ => [new() { Id = "a", Adresse = "192.168.178.61" }, new() { Id = "b", Adresse = "192.168.178.62:80", Drehung = 1 },
                new() { Id = "c", Art = Art.netz, Adresse = "rtsp://192.168.178.63/2" }, new() { Id = "d", Art = Art.netz, Adresse = "rtsp://192.168.178.63/9" }, new() { Id = "e", Adresse = "192.168.178.64" }]);
            await using var z = new Zentrale(ablage, new Offen(), "gibt-es-nicht") { AshtaPrint = new(datei) };
            await z.ZustandAsync();
            Kamera K(string id) => ablage.Liste().Single(k => k.Id == id);
            Assert.Equal((2, new Bereich(0.1, 0, 0.5, 1)), (K("a").Drehung, K("a").Zuschnitt));
            Assert.Equal(new Bereich(0, 0, 0.2, 0.1), Assert.Single(K("a").Verdeckt));
            Assert.Equal((1, new Bereich(0.75, 0, 0.25, 0.5)), (K("b").Drehung, K("b").Zuschnitt));   // eigene Drehung bleibt, der Ausschnitt dreht mit
            Assert.Equal((3, 0), (K("c").Drehung, K("d").Drehung));
            Assert.False(K("e").BildEingestellt);

            z.Zuschneiden("a", null, [new(0.5, 0.5, 2, 2)]);   // ab jetzt gilt die Einstellung hier
            await z.ZustandAsync();
            Assert.Null(K("a").Zuschnitt);
            Assert.Equal(new Bereich(0.5, 0.5, 0.5, 0.5), Assert.Single(K("a").Verdeckt));
        }
        finally { d.Delete(true); }
    }

    [Fact]
    public void Zwei_Programme_sehen_dieselbe_Liste()
    {
        var d = Directory.CreateTempSubdirectory();
        try
        {
            var datei = Path.Combine(d.FullName, "kameras.json");
            Ablage a = new(datei), b = new(datei);
            a.Aendern(l => [.. l, new Kamera { Name = "Cam1", Art = Art.yi }]);
            Assert.Equal("Cam1", Assert.Single(b.Liste()).Name);
            File.SetLastWriteTimeUtc(datei, DateTime.UtcNow.AddMinutes(-1));
            b.Aendern(l => [.. l, new Kamera { Name = "Cam2" }]);
            Assert.Equal(2, a.Liste().Count);
            File.WriteAllText(datei, "{kaputt");
            Assert.ThrowsAny<Exception>(() => a.Aendern(l => []));
            Assert.Equal("{kaputt", File.ReadAllText(datei));   // nichts überschrieben
        }
        finally { d.Delete(true); }
    }

    /// <summary>Der neue Zugang gilt erst ab dem Neustart und darf dann bei mehreren Abfragen hintereinander nicht verloren gehen.</summary>
    [Fact]
    public async Task Neuer_Zugang_bleibt_nach_dem_Neustart_erhalten()
    {
        var d = Directory.CreateTempSubdirectory();
        using var kamera = new HttpListener();
        int port = Random.Shared.Next(20000, 50000);
        kamera.Prefixes.Add($"http://127.0.0.1:{port}/");
        kamera.Start();
        var soll = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("neu:geheim"));
        _ = Task.Run(async () =>
        {
            while (kamera.IsListening)
            {
                HttpListenerContext c;
                try { c = await kamera.GetContextAsync(); } catch { return; }
                c.Response.StatusCode = c.Request.Headers["Authorization"] == soll ? 200 : 401;
                c.Response.OutputStream.Write("{\"name\":\"yi-hack-mstar\",\"SWITCH_ON\":\"yes\",}"u8);
                c.Response.Close();
            }
        });
        try
        {
            var ablage = new Ablage(Path.Combine(d.FullName, "kameras.json"));
            ablage.Aendern(_ => [new Kamera { Name = "Cam", Art = Art.yi, Adresse = $"127.0.0.1:{port}", BenutzerNeu = "neu", PasswortNeuGeschuetzt = "geheim" }]);
            await using var z = new Zentrale(ablage, new Offen(), "gibt-es-nicht") { Takt = TimeSpan.FromMilliseconds(100) };
            for (int i = 0; i < 50 && ablage.Liste()[0].BenutzerNeu.Length > 0; i++) { await z.ZustandAsync(); await Task.Delay(100); }
            await Task.Delay(500);
            var k = ablage.Liste()[0];
            Assert.Equal(("neu", "geheim", "", ""), (k.Benutzer, k.PasswortGeschuetzt, k.BenutzerNeu, k.PasswortNeuGeschuetzt));
        }
        finally { kamera.Stop(); d.Delete(true); }
    }

    private sealed class Offen : ISchutz
    {
        public string Schuetzen(string klartext) => klartext;
        public string? Oeffnen(string geschuetzt) => geschuetzt;
    }
}
