using System.Net;
using System.Text;
using AshtaPrint.Kern;
using Xunit;

public class GcodeTests
{
    static Task<GcodeInfo> Text(string s) => GcodeInfo.LesenAsync(new MemoryStream(Encoding.UTF8.GetBytes(s)));
    static readonly Filament Petg = Filament.Vorgaben()[0], Pla = Filament.Vorgaben()[1];

    [Fact]
    public async Task Benchy_wird_richtig_gelesen()
    {
        await using var f = File.OpenRead("Daten/Benchy_kurz.gcode");
        var g = await GcodeInfo.LesenAsync(f);
        Assert.Equal(TimeSpan.FromSeconds(8837), g.Druckzeit);
        Assert.Equal(4.62162, g.FilamentMeter);
        Assert.Equal(0.2, g.Schichthoehe);
        Assert.Equal(240, g.Schichten);
        Assert.Equal(48.04, g.MaxZ);
        Assert.Equal("Creality Ender-3 Pro", g.Zieldrucker);
        Assert.Equal(230, g.DueseErsteSchicht);
        Assert.Equal(230, g.DueseDruck);
        Assert.Equal(75, g.Bett);
        Assert.True(g.HatHoming);
        Assert.True(g.HatBettmessung);
        Assert.False(g.MisstKaltesBett);
        Assert.Equal("40", g.ProfilAenderungen["speed_print"]);
        Assert.Equal("230.0", g.ProfilAenderungen["material_print_temperature"]);
        Assert.Equal("0.24", g.ProfilAenderungen["layer_height_0"]);
        Assert.DoesNotContain(Regeln.Pruefen(g, Petg, Drucker.Ender3Pro), b => b.Stufe == Stufe.Warnung);
        Assert.Contains(Regeln.Pruefen(g, Pla, Drucker.Ender3Pro), b => b.Stufe == Stufe.Warnung && b.Titel.StartsWith("Bett"));
    }

    [Fact]
    public async Task Falsche_Temperatur_und_Groesse_warnen()
    {
        var g = await Text(";MINX:5\n;MINY:5\n;MAXX:230\n;MAXY:50\n;MAXZ:10\nG28\nG29\nM140 S60\nM190 S60\nM109 S200\n;LAYER:0\nM106 S255\n;LAYER:1\nG1 X1\n;LAYER:2\nM104 S0\n");
        var b = Regeln.Pruefen(g, Petg, Drucker.Ender3Pro);
        Assert.True(g.MisstKaltesBett);
        Assert.Equal(200, g.DueseDruck);
        Assert.Contains(b, x => x.Titel.Contains("Düse: 200 °C ist zu niedrig"));
        Assert.Contains(b, x => x.Titel.Contains("ragt über"));
        Assert.Contains(b, x => x.Titel.Contains("Lüfter läuft meist mit 100 %"));
        Assert.Equal(Stufe.Warnung, b[0].Stufe);
    }

    [Fact]
    public async Task Kurze_Luefterspitzen_loesen_keinen_Hinweis_aus()
    {
        var g = await Text("G28\n;LAYER:0\nM106 S102\n;LAYER:1\n;LAYER:2\nM106 S255\n;LAYER:3\nM106 S102\n;LAYER:4\nM106 S0\n");
        Assert.Equal(40, g.LuefterProzent);
        Assert.DoesNotContain(Regeln.Pruefen(g, Petg, Drucker.Ender3Pro), x => x.Titel.StartsWith("Lüfter"));
    }

    [Fact]
    public async Task Wandzahl_aus_Bahnen_oder_Profil()
    {
        const string schicht = ";LAYER:0\nG0 X0 Y0\n;TYPE:WALL-INNER\nG1 X1 Y0 E1\nG1 X1 Y1 E2\nG0 X2 Y2\nG1 X3 E3\nG1 F600 E1\n;TYPE:WALL-OUTER\nG1 X4 E4\n;TYPE:FILL\nG0 X1\nG1 X9 E9\n";
        var g = await Text(schicht);
        Assert.Equal(3, g.Wandzahl);
        Assert.True(g.WandzahlGeschaetzt);
        g = await Text(schicht + ";SETTING_3 {\"extruder_quality\": [\"[values]\\\\nwall_line_count = 5\\\\n\"]}\n");
        Assert.Equal(5, g.Wandzahl);
        Assert.False(g.WandzahlGeschaetzt);
        Assert.Null((await Text("G28\n")).Wandzahl);
    }

    [Fact]
    public async Task Leere_Datei_stuerzt_nicht_ab()
    {
        var b = Regeln.Pruefen(await Text(""), Pla, Drucker.Ender3Pro);
        Assert.Contains(b, x => x.Titel.StartsWith("Kein Homing"));
    }
}

public class ClientTests
{
    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Anfragen { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        { Anfragen.Add(r); return Task.FromResult(f(r)); }
    }
    static HttpResponseMessage J(string s, HttpStatusCode c = HttpStatusCode.OK) => new(c) { Content = new StringContent(s, Encoding.UTF8, "application/json") };

    const string Job = """{"state":"Printing","job":{"file":{"name":"a b.gcode","display":"a b.gcode","origin":"local","path":"ordner/a b.gcode"}},"progress":{"completion":41.5,"printTimeLeft":912}}""";

    [Fact]
    public async Task Status_waehrend_des_Drucks()
    {
        var h = new Fake(r => r.RequestUri!.AbsolutePath == "/api/job" ? J(Job)
            : J("""{"temperature":{"tool0":{"actual":224.8,"target":225.0},"bed":{"actual":75.1,"target":75}}}"""));
        using var c = new OctoPrintClient("octopi.local", "geheim", h);
        var s = await c.StatusAsync();
        Assert.Equal(224.8, s.Duese);
        Assert.Equal(TimeSpan.FromSeconds(912), s.Rest);
        Assert.All(h.Anfragen, r => Assert.Equal(HttpMethod.Get, r.Method));
        Assert.All(h.Anfragen, r => Assert.Equal("Bearer geheim", r.Headers.Authorization!.ToString()));
    }

    static DruckStatus Laeuft(double? rest, double? gedruckt, string zustand = "Printing") => new(zustand, 215, 215, 60, 60, "a.gcode", "local", "a.gcode", 44,
        rest is { } r ? TimeSpan.FromMinutes(r) : null, null, gedruckt is { } g ? TimeSpan.FromMinutes(g) : null);

    [Fact]
    public void Fertigzeit_nach_OctoPrint_und_Cura()
    {
        var jetzt = new DateTime(2026, 12, 31, 15, 23, 0);
        var cura = TimeSpan.FromMinutes(451);
        Assert.Equal("Fertig gegen 21:35 Uhr laut OctoPrint, gegen 18:07 Uhr laut Cura", Regeln.Fertigzeit(Laeuft(372, 287), cura, jetzt));
        Assert.Equal("Fertig gegen 21:35 Uhr laut OctoPrint", Regeln.Fertigzeit(Laeuft(372, 287), null, jetzt));
        Assert.Equal("Fertig gegen 18:07 Uhr laut Cura", Regeln.Fertigzeit(Laeuft(null, 287), cura, jetzt));
        Assert.Equal("Fertig gegen 15:33 Uhr laut OctoPrint, die Vorhersage von Cura ist schon vorbei", Regeln.Fertigzeit(Laeuft(10, 460), cura, jetzt));
        Assert.Equal("Fertig morgen gegen 01:23 Uhr laut OctoPrint", Regeln.Fertigzeit(Laeuft(600, 1), null, jetzt));
        Assert.Null(Regeln.Fertigzeit(Laeuft(372, 287, "Paused"), cura, jetzt));
    }

    [Fact]
    public async Task Vorhersage_holt_nur_den_Anfang_der_Datei()
    {
        var h = new Fake(r => r.RequestUri!.AbsolutePath.StartsWith("/api/") ? J("""{"refs":{"download":"http://octopi.local/downloads/files/local/a.gcode"}}""")
            : new(HttpStatusCode.PartialContent) { Content = new StringContent(";FLAVOR:Marlin\n;TIME:27060\nG28\n") });
        using var c = new OctoPrintClient("octopi.local", "k", h);
        Assert.Equal(TimeSpan.FromSeconds(27060), await c.VorhersageAsync("a.gcode"));
        Assert.Equal("bytes=0-8191", h.Anfragen[^1].Headers.Range!.ToString());
    }

    [Fact]
    public async Task Getrennter_Drucker_ist_kein_Fehler()
    {
        var h = new Fake(r => r.RequestUri!.AbsolutePath == "/api/job"
            ? J("""{"state":"Offline","job":{"file":{"name":null}},"progress":{"completion":null,"printTimeLeft":null}}""")
            : J("{}", HttpStatusCode.Conflict));
        using var c = new OctoPrintClient("http://octopi.local/", "k", h);
        var s = await c.StatusAsync();
        Assert.Equal("Offline", s.Zustand);
        Assert.Null(s.Duese);
        Assert.Null(s.Rest);
    }

    [Fact]
    public async Task Schluessel_nach_Bestaetigung()
    {
        int n = 0;
        var h = new Fake(r => r.Method == HttpMethod.Post
            ? J("""{"app_token":"T1","auth_dialog":"http://octopi.local/plugin/appkeys/auth/U1"}""", HttpStatusCode.Created)
            : n++ == 0 ? J("{}", HttpStatusCode.Accepted) : J("""{"api_key":"K1"}"""));
        using var c = new OctoPrintClient("octopi.local", null, h);
        var a = await c.SchluesselAnfragenAsync();
        Assert.Equal("http://octopi.local/plugin/appkeys/auth/U1", a.BestaetigungsSeite);
        Assert.Equal("K1", await c.AufSchluesselWartenAsync(a));
        Assert.EndsWith("/plugin/appkeys/request/T1", h.Anfragen[^1].RequestUri!.ToString());
    }

    [Theory]
    [InlineData("http://boese.example/x")]
    [InlineData("https://boese.example/x")]
    [InlineData("file:///C:/x.exe")]
    public async Task Fremde_Bestaetigungsseite_wird_verworfen(string seite)
    {
        using var c = new OctoPrintClient("octopi.local", null, new Fake(_ => J($$"""{"app_token":"T","auth_dialog":"{{seite}}"}""", HttpStatusCode.Created)));
        Assert.Null((await c.SchluesselAnfragenAsync()).BestaetigungsSeite);
    }

    [Fact]
    public async Task Datei_wird_nur_vom_eigenen_Server_geladen()
    {
        var h = new Fake(r => r.RequestUri!.AbsolutePath.StartsWith("/api/files")
            ? J("""{"refs":{"download":"http://anderer.host/downloads/files/local/ordner/a%20b.gcode"}}""")
            : new(HttpStatusCode.OK) { Content = new StringContent(";TIME:60\nG28\n") });
        using var c = new OctoPrintClient("octopi.local", "k", h);
        var g = await c.DateiLesenAsync("local", "ordner/a b.gcode");
        Assert.Equal(TimeSpan.FromMinutes(1), g.Druckzeit);
        Assert.Equal("http://octopi.local/downloads/files/local/ordner/a%20b.gcode", h.Anfragen[^1].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Dateiliste_mit_Ordnern_zuletzt_gedruckte_zuerst()
    {
        var h = new Fake(_ => J("""
            {"files":[
              {"name":"neu.gcode","display":"neu.gcode","path":"neu.gcode","type":"machinecode","date":1798000300},
              {"name":"o","type":"folder","path":"o","children":[
                {"name":"b.gcode","display":"Bö.gcode","path":"o/b.gcode","type":"machinecode","date":1798000000,"prints":{"success":1,"failure":0,"last":{"success":true,"date":1798000200.5}}}]},
              {"name":"a.gcode","path":"a.gcode","type":"machinecode","date":1798000000,"prints":{"last":{"success":false,"date":1798000100}}},
              {"name":"x.stl","path":"x.stl","type":"model"}]}
            """));
        using var c = new OctoPrintClient("octopi.local", "k", h);
        var l = await c.DateienAsync();
        Assert.Equal(["Bö.gcode", "a.gcode", "neu.gcode"], l.Select(d => d.Name));
        Assert.Equal("o/b.gcode", l[0].Pfad);
        Assert.True(l[0].Erfolg);
        Assert.False(l[1].Erfolg);
        Assert.Null(l[2].Gedruckt);
        Assert.Equal(HttpMethod.Get, Assert.Single(h.Anfragen).Method);
    }

    [Fact]
    public async Task Fehlendes_Recht_gibt_klare_Meldung()
    {
        using var c = new OctoPrintClient("octopi.local", "k", new Fake(_ => J("{}", HttpStatusCode.Forbidden)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => c.StatusAsync());
    }

    [Theory]
    [InlineData("http://octopi.local/?#temp", false)]
    [InlineData("http://OCTOPI.local:8080/?action=stream", false)]
    [InlineData("https://octoprint.org/", true)]
    [InlineData("http://octopi.local.example.org/", true)]
    [InlineData("about:blank", false)]
    [InlineData("blob:http://octopi.local/1", false)]
    public void Links_nach_aussen_werden_erkannt(string ziel, bool aussen) =>
        Assert.Equal(aussen, OctoPrintClient.FuehrtNachAussen(OctoPrintClient.BasisAdresse("octopi.local"), ziel));

    [Theory]
    [InlineData("MINTEMP triggered, system stopped! Heater_ID: bed - Printer halted. kill() called!", "Temperatur zu niedrig gemessen", "Heizbett")]
    [InlineData("Thermal Runaway, system stopped! Heater_ID: E0", "Temperatur außer Kontrolle", "Düse")]
    [InlineData("THERMAL RUNAWAY\r\nPRINTER HALTED", "Temperatur außer Kontrolle", null)]
    [InlineData("TMC CONNECTION ERROR", "Verbindung zu den Motortreibern gestört", null)]
    [InlineData("Printer halted. kill() called!", "Drucker angehalten", null)]
    [InlineData("Too many consecutive timeouts, printer still connected and alive?", "Drucker antwortet nicht mehr", null)]
    public void Fehlermeldungen_werden_erkannt(string meldung, string titel, string? bauteil)
    {
        Assert.Equal(titel, Fehlerhilfe.Finde(meldung)?.Titel);
        Assert.Equal(bauteil, Fehlerhilfe.Bauteil(meldung));
    }

    [Fact]
    public void Jedes_Beispiel_fuehrt_zu_seiner_Erklaerung()
    {
        Assert.All(Fehlerhilfe.Bekannte, f => Assert.Same(f, Fehlerhilfe.Finde(f.Beispiel)));
        Assert.Null(Fehlerhilfe.Finde("Irgendwas ganz anderes"));
        Assert.Contains("kennt AshtaPrint nicht", Fehlerhilfe.Text("Irgendwas ganz anderes"));
    }

    [Fact]
    public async Task Letzter_Fehler_aus_OctoPrint()
    {
        async Task<DruckerFehler?> Frage(HttpResponseMessage r)
        {
            var h = new Fake(_ => r);
            using var c = new OctoPrintClient("octopi.local", "k", h);
            var f = await c.LetzterFehlerAsync();
            Assert.Equal("/api/printer/error", Assert.Single(h.Anfragen).RequestUri!.AbsolutePath);
            return f;
        }
        Assert.Equal(new DruckerFehler("MINTEMP triggered", "cancel"), await Frage(J("""{"error":"MINTEMP triggered","reason":"firmware","consequence":"cancel"}""")));
        Assert.Null(await Frage(J("""{"error":"","reason":""}""")));
        Assert.Null(await Frage(J("{}", HttpStatusCode.NotFound)));
    }

    [Fact]
    public void Alte_Einstellungen_werden_ergaenzt()
    {
        var eigen = new Filament("petg", 225, 245, 70, 80, 50);
        Assert.Equal(["petg", "PLA", "TPU", "ABS"], Filament.Ergaenzt([eigen]).Select(f => f.Name));
        Assert.Same(Drucker.Ender3Pro, Drucker.Zugeordnet(new("Ender-3 Pro", 220, 220, 250, 240)));
        Assert.Equal("Ender-3 Pro (angepasst)", Drucker.Zugeordnet(new("Ender-3 Pro", 220, 220, 250, 280)).Name);
    }

    [Fact]
    public void Druckerliste_ist_eindeutig_und_plausibel()
    {
        Assert.Equal(Drucker.Vorgaben.Count, Drucker.Vorgaben.Select(d => d.Name.ToLowerInvariant()).Distinct().Count());
        Assert.All(Drucker.Vorgaben, d =>
        {
            Assert.InRange(d.Breite, 100, 500);
            Assert.InRange(d.Tiefe, 100, 500);
            Assert.InRange(d.Hoehe, 100, 500);
            Assert.InRange(d.DueseGrenze, 230, 300);
            Assert.InRange(d.BettGrenze!.Value, 50, 130);
        });
        // Diese Namen und Werte stecken in gespeicherten Einstellungen aus 0.6.
        Drucker[] alt =
        [
            new("Ender-3", 220, 220, 250, 240, 100), new("Ender-3 Pro", 220, 220, 250, 240, 100), new("Ender-3 V2", 220, 220, 250, 240, 100),
            new("Ender-3 S1", 220, 220, 270, 260, 100), new("Ender-3 S1 Pro", 220, 220, 270, 300, 110), new("Ender-3 V3 SE", 220, 220, 250, 260, 100),
            new("Prusa MINI+", 180, 180, 180, 280, 100), new("Prusa i3 MK3S+", 250, 210, 210, 290, 120), new("Prusa MK4S", 250, 210, 220, 290, 120),
            new("Anycubic Kobra 2", 220, 220, 250, 260, 110), new("Elegoo Neptune 3 Pro", 225, 225, 280, 260, 100), new("Sovol SV06", 220, 220, 250, 300, 100),
        ];
        Assert.All(alt, d => Assert.Contains(d, Drucker.Vorgaben));
    }

    [Theory]
    [InlineData("ender 3 pro", "Ender-3 Pro")]
    [InlineData("creality ender3", "Ender-3 V2")]
    [InlineData("MK3S+", "Prusa i3 MK3S+")]
    [InlineData("kobra2", "Anycubic Kobra 2 Neo")]
    public void Suche_findet_Drucker(string text, string erwartet) =>
        Assert.Contains(DruckerListe.Suche(text), t => t.Modell.Name == erwartet);

    [Fact]
    public void Suche_ohne_Treffer_ist_leer() => Assert.Empty(DruckerListe.Suche("gibt es nicht"));

    [Fact]
    public async Task ABS_auf_dem_Ender_warnt_vor_zu_viel_Hitze()
    {
        var g = await GcodeInfo.LesenAsync(new MemoryStream(Encoding.UTF8.GetBytes("M140 S110\nM190 S110\nM104 S255\nM109 S255\nG28\n;LAYER:0\n")));
        var abs = Filament.Vorgaben().Single(f => f.Name == "ABS");
        var b = Regeln.Pruefen(g, abs, Drucker.Ender3Pro);
        Assert.Contains(b, x => x.Stufe == Stufe.Warnung && x.Titel.StartsWith("Düse wird bis 255"));
        Assert.Contains(b, x => x.Stufe == Stufe.Warnung && x.Titel.StartsWith("Bett soll 110"));
        Assert.Contains(b, x => x.Titel == "Tipps für ABS");
        Assert.DoesNotContain(Regeln.Pruefen(g, abs, Drucker.Vorgaben.Single(d => d.Name == "Prusa MK4S")), x => x.Stufe == Stufe.Warnung);
    }

    [Fact]
    public async Task Erreichbarkeit_ist_schnell_geklaert()
    {
        var horcher = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        horcher.Start();
        var adresse = new Uri($"http://127.0.0.1:{((IPEndPoint)horcher.LocalEndpoint).Port}/");
        // Nimmt nur die Verbindung an und antwortet nicht: ein Pi, der gerade startet.
        Assert.True(await OctoPrintClient.ErreichbarAsync(adresse, TimeSpan.FromSeconds(2)));
        horcher.Stop();
        Assert.False(await OctoPrintClient.ErreichbarAsync(adresse, TimeSpan.FromSeconds(2)));

        using var ende = new CancellationTokenSource();
        ende.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OctoPrintClient.ErreichbarAsync(adresse, TimeSpan.FromSeconds(2), ende.Token));
    }

    [Fact]
    public async Task Nicht_erreichbar_gibt_nach_der_Frist_auf()
    {
        var uhr = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(await OctoPrintClient.ErreichbarAsync(new Uri("http://192.0.2.1/"), TimeSpan.FromMilliseconds(500)));
        Assert.False(await OctoPrintClient.ErreichbarAsync(new Uri("http://gibt-es-nicht.invalid/"), TimeSpan.FromMilliseconds(500)));
        Assert.True(uhr.Elapsed < TimeSpan.FromSeconds(5));
    }
}
