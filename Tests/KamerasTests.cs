using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using AshtaPrint.Kern;
using Xunit;

public class CuraNamenTests
{
    [Theory]
    [InlineData("adhesion_type", "brim", "Haftung: Brim")]
    [InlineData("speed_print", "40", "Drucktempo: 40 mm/s")]
    [InlineData("support_z_distance", "0.2", "Abstand der Stützen senkrecht: 0,2 mm")]
    [InlineData("support_enable", "True", "Stützen: an")]
    [InlineData("retraction_combing", "infill", "Leerfahrten im Druck halten: nur in der Füllung")]
    [InlineData("top_layers", "4", "Schichten oben: 4")]
    [InlineData("infill_angles", "[45]", "Cura infill_angles: [45]")]
    public void Verstaendlich(string name, string wert, string zeile)
    {
        Assert.Equal(zeile, CuraNamen.Zeile(name, wert));
        Assert.Equal(zeile, CuraNamen.Lesbar($"Cura {name}: {wert}"));
        Assert.Equal(zeile, CuraNamen.Lesbar(zeile));
    }
}

public class WeitereKameraTests
{
    [Fact]
    public void Bereiche()
    {
        Assert.Equal(new Bereich(0, 0.25, 0.5, 0.75), Bereich.Aus(0.5, 1.4, -0.2, 0.25));
        Assert.Null(Bereich.Aus(0.5, 0.1, 0.501, 0.9));
        // Nach außen gerundet, und ein ganzes Bild bleibt ganz.
        Assert.Equal((3, 0, 5, 10), new Bereich(0.31, 0, 0.42, 1).Punkte(10, 10));
        Assert.Equal((0, 0, 1920, 1088), new Bereich(0, 0, 1, 1).Punkte(1920, 1088));
        Assert.Equal((1, 2, 2, 1), new Bereich(0.1, 0.2, 0.2, 0.1).Punkte(10, 10));

        var k = new KameraEinstellung { Zuschnitt = new(0, 0, 0.5, 0.25), Verdeckt = [new(0.5, 0.5, 0.25, 0.5)] };
        Assert.Equal(new Bereich(0.75, 0, 0.25, 0.5), k.Weitergedreht().Zuschnitt);
        var rund = k.Weitergedreht().Weitergedreht().Weitergedreht().Weitergedreht();
        Assert.Equal((0, k.Zuschnitt, k.Verdeckt[0]), (rund.Drehung, rund.Zuschnitt, rund.Verdeckt[0]));
    }

    [Fact]
    public void Speichern_und_laden()
    {
        var k = new KameraEinstellung { Name = "Seite", Adresse = "http://kamera/bild.jpg", Zuschnitt = new(0, 0, 0.5, 0.5), Verdeckt = [new(0.1, 0.1, 0.1, 0.1)], Drehung = 2 };
        var neu = JsonSerializer.Deserialize<KameraEinstellung>(JsonSerializer.Serialize(k))!;
        Assert.Equal((k.Id, k.Zuschnitt, k.Verdeckt[0], 2), (neu.Id, neu.Zuschnitt, neu.Verdeckt[0], neu.Drehung));
        Assert.False(neu.IstOctoPrint);
    }

    [Fact]
    public void Adressen()
    {
        Assert.Equal("http://192.168.178.60/bild.jpg", Kameraabruf.Lesen(" 192.168.178.60/bild.jpg ").Adresse.AbsoluteUri);
        var (a, b, p) = Kameraabruf.Lesen("http://ich:ge%40heim@kamera:81/snap?res=high&x=no");
        Assert.Equal(("http://kamera:81/snap?res=high&x=no", "ich", "ge@heim"), (a.AbsoluteUri, b, p));
        Assert.Contains("Einzelbild", Assert.Throws<ArgumentException>(() => Kameraabruf.Lesen("rtsp://kamera/live")).Message);
        Assert.Throws<ArgumentException>(() => Kameraabruf.Lesen("file:///C:/x.jpg"));
        Assert.Throws<ArgumentException>(() => Kameraabruf.Lesen(""));

        Assert.Equal("rtsp://kamera/ch0_0.h264", Kameraabruf.LivebildLesen("rtsp://kamera/ch0_0.h264").AbsoluteUri);
        Assert.Throws<ArgumentException>(() => Kameraabruf.LivebildLesen("rtsp://ich:pw@kamera/live"));
        Assert.Throws<ArgumentException>(() => Kameraabruf.LivebildLesen("--intf=http"));
        Assert.Throws<ArgumentException>(() => Kameraabruf.LivebildLesen("file:///C:/x"));
    }

    /// <summary>Kleine Kamera im Test: beantwortet jede Anfrage und merkt sich die Köpfe.</summary>
    static async Task<(string Fehler, byte[]? Bild, List<string> Anfragen)> Frage(Func<string, string> kopf, byte[] inhalt, string benutzer = "", string passwort = "")
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var anfragen = new List<string>();
        using var ende = new CancellationTokenSource();
        var server = Task.Run(async () =>
        {
            while (true)
            {
                using var c = await l.AcceptTcpClientAsync(ende.Token);
                var s = c.GetStream();
                var t = "";
                var puffer = new byte[4096];
                while (!t.Contains("\r\n\r\n")) { int n = await s.ReadAsync(puffer, ende.Token); if (n == 0) break; t += Encoding.ASCII.GetString(puffer, 0, n); }
                anfragen.Add(t);
                await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {kopf(t)}\r\nContent-Length: {inhalt.Length}\r\nConnection: close\r\n\r\n"), ende.Token);
                await s.WriteAsync(inhalt, ende.Token);
            }
        });
        try { return ("", await Kameraabruf.HolenAsync(new($"http://127.0.0.1:{((IPEndPoint)l.LocalEndpoint).Port}/snap"), benutzer, passwort, hoechstens: TimeSpan.FromSeconds(5)), anfragen); }
        catch (InvalidOperationException ex) { return (ex.Message, null, anfragen); }
        finally { ende.Cancel(); l.Stop(); }
    }

    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 9];

    [Fact]
    public async Task Bild_mit_und_ohne_Anmeldung()
    {
        var (_, bild, anfragen) = await Frage(_ => "200 OK", Jpeg);
        Assert.Equal(Jpeg, bild);
        Assert.DoesNotContain("Authorization", anfragen[0]);

        string Geschuetzt(string t) => t.Contains("Authorization: Basic " + Convert.ToBase64String("ich:geheim"u8)) ? "200 OK" : "401 Unauthorized\r\nWWW-Authenticate: Basic realm=\"k\"";
        Assert.Equal(Jpeg, (await Frage(Geschuetzt, Jpeg, "ich", "geheim")).Bild);
        Assert.Contains("lehnt Benutzer oder Passwort ab", (await Frage(Geschuetzt, Jpeg, "ich", "falsch")).Fehler);
        Assert.Contains("verlangt Benutzer und Passwort", (await Frage(Geschuetzt, Jpeg)).Fehler);

        var digest = await Frage(t => t.Contains("Authorization: Digest ") ? "200 OK" : "401 Unauthorized\r\nWWW-Authenticate: Digest realm=\"k\", nonce=\"abc\", qop=\"auth\"", Jpeg, "ich", "geheim");
        Assert.Equal(Jpeg, digest.Bild);
        Assert.DoesNotContain(digest.Anfragen, a => a.Contains("geheim"));
    }

    [Fact]
    public async Task Klare_Meldungen()
    {
        Assert.Contains("Livebild", (await Frage(_ => "200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary=x", Jpeg)).Fehler);
        Assert.Contains("kein Bild", (await Frage(_ => "200 OK", "<html>"u8.ToArray())).Fehler);
        Assert.Contains("Fehler 404", (await Frage(_ => "404 Not Found", [])).Fehler);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Kameraabruf.HolenAsync(new("http://127.0.0.1:1/"), "", ""));
        Assert.Contains("nicht erreichbar", ex.Message);
    }

    [Fact]
    public async Task Zugangsdaten_bleiben_beim_Rechner()
    {
        var andere = new TcpListener(IPAddress.Loopback, 0);
        andere.Start();
        int port = ((IPEndPoint)andere.LocalEndpoint).Port;
        var gehoert = new StringBuilder();
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 2; i++)
            {
                using var c = await andere.AcceptTcpClientAsync();
                var p = new byte[4096];
                gehoert.Append(Encoding.ASCII.GetString(p, 0, await c.GetStream().ReadAsync(p)));
                await c.GetStream().WriteAsync("HTTP/1.1 401 Unauthorized\r\nWWW-Authenticate: Basic realm=\"x\"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
            }
        });
        await Frage(_ => $"302 Found\r\nLocation: http://127.0.0.1:{port}/", [], "ich", "geheim");
        andere.Stop();
        Assert.Contains("GET / ", gehoert.ToString());
        Assert.DoesNotContain("Authorization", gehoert.ToString());
    }

    [Theory]
    [InlineData("rtsp://192.168.178.60/ch0_0.h264", "", "", "rtsp://192.168.178.60/ch0_0.h264")]
    [InlineData("rtsp://192.168.178.60:8554/a?b=1&c=2", "ich", "", "rtsp://ich:@192.168.178.60:8554/a?b=1&c=2")]
    [InlineData("rtsp://kamera/x", "a@b", "p:/#\"\\${X}'ä", "rtsp://a%40b:p%3A%2F%23%22%5C%24%7BX%7D%27%C3%A4@kamera/x")]
    [InlineData("rtsp://kamera/x#header=y", "", "", "rtsp://kamera/x")]
    public void Livebild_mit_Zugang(string adresse, string benutzer, string passwort, string erwartet) =>
        Assert.Equal(erwartet, Kameraabruf.LivebildMitZugang(Kameraabruf.LivebildLesen(adresse), benutzer, passwort));

    [Fact]
    public void Livebild_kann_nichts_in_die_Einstellungen_schmuggeln()
    {
        var a = Kameraabruf.LivebildMitZugang(Kameraabruf.LivebildLesen("rtsp://kamera/\"\\${PATH}\nexec:x"), "u\"\n", "$\\");
        Assert.DoesNotContain(a, c => c is '"' or '\\' or '\n' or '$');
    }

    [Fact]
    public void Livebild_der_OctoPrint_Kamera()
    {
        var pi = new Uri("http://octopi.local/");
        string[] Liste(string? strom) => [.. Kamera.Stromkandidaten(pi, strom).Select(u => u.ToString())];
        Assert.Equal(["http://octopi.local/webcam/?action=stream"], Liste("/webcam/?action=stream"));
        Assert.Equal(["http://octopi.local:8080/?action=stream", "http://octopi.local/webcam/?action=stream"], Liste("http://127.0.0.1:8080/?action=stream"));
        Assert.Equal(["http://octopi.local/webcam/?action=stream"], Liste("webrtc://octopi.local/x"));
        Assert.Equal(["http://octopi.local/webcam/?action=stream"], Liste(null));
    }
}
