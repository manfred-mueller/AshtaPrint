using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using AshtaPrint.Kern;
using Xunit;

namespace AshtaPrint.Tests;

public class KlartextTests
{
    static async Task<Exception> Fang(Func<Task> f) => await Record.ExceptionAsync(f) ?? throw new Exception("kein Fehler");

    sealed class Antwort(Func<CancellationToken, Task<HttpResponseMessage>> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => f(ct);
    }

    static async Task<string> Status(Func<CancellationToken, Task<HttpResponseMessage>> f)
    {
        using var c = new OctoPrintClient("octopi.local", "k", new Antwort(f));
        return Klartext.Fuer(await Fang(() => c.StatusAsync()));
    }

    [Fact]
    public async Task Zeitablauf_wie_im_Bildschirmfoto()
    {
        using var h = new HttpClient(new Antwort(async ct => { await Task.Delay(-1, ct); return new(); })) { Timeout = TimeSpan.FromMilliseconds(50) };
        var ex = await Fang(() => h.GetAsync("http://octopi.local/"));
        Assert.Contains("HttpClient.Timeout", ex.Message);
        Assert.Equal("OctoPrint hat nicht rechtzeitig geantwortet.", Klartext.Fuer(ex));
        Assert.True(Klartext.IstVoruebergehend(ex));
    }

    [Fact]
    public async Task Antworten_von_OctoPrint()
    {
        Assert.Contains("läuft darauf gerade nicht (Fehler 503)", await Status(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
        Assert.Contains("Fehler 500", await Status(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError))));
        Assert.StartsWith("OctoPrint lehnt den Zugriff ab.", await Status(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden))));   // eigener Text
        Assert.StartsWith("Die Daten sind beschädigt", await Status(_ => Task.FromResult(new HttpResponseMessage { Content = new StringContent("<html>") })));
        Assert.StartsWith("OctoPrint ist nicht erreichbar", await Status(_ => throw new HttpRequestException("No connection could be made", new SocketException(10061))));
    }

    [Fact]
    public async Task Eigene_Texte_bleiben_fremde_nicht()
    {
        Assert.Equal("Die Adresse von OctoPrint ist ungültig.", Klartext.Fuer(Record.Exception(() => new OctoPrintClient("http://"))!));
        Assert.StartsWith("„a“ wurde auf dem Pi gelöscht", Klartext.Fuer(new DateiVeraendert("a")));
        // Dieselben Klassen, aber von .NET geworfen
        Assert.StartsWith("Es ist ein unerwarteter Fehler", Klartext.Fuer(Record.Exception(() => { _ = Array.Empty<int>().First(); })!));
        Assert.StartsWith("Es ist ein unerwarteter Fehler", Klartext.Fuer(Record.Exception(() => { _ = new Uri("x:/a").MakeRelativeUri(null!); })!));
        Assert.StartsWith("Die Datei oder der Ordner", Klartext.Fuer(await Fang(() => File.ReadAllTextAsync("/gibt/es/nicht"))));
        Assert.StartsWith("Die Daten sind", Klartext.Fuer(Record.Exception(() => { JsonDocument.Parse("{"); })!));
        Assert.Equal("Ein anderes Programm benutzt die Datei gerade.", Klartext.Fuer(new IOException("in use", unchecked((int)0x80070020))));
        Assert.Equal("Auf dem Datenträger ist kein Platz mehr.", Klartext.Fuer(new IOException("full", unchecked((int)0x80070070))));
    }

    [Theory]
    [InlineData("Detecting serial connection", "Sucht den Drucker")]
    [InlineData("Transferring file to printer", "Überträgt eine Datei zum Drucker")]
    [InlineData("Error", "Fehler")]
    public void Zustaende(string englisch, string deutsch) =>
        Assert.Equal(deutsch, new DruckStatus(englisch, null, null, null, null, null, null, null, null, null, null).ZustandDeutsch);

    /// <summary>Neue Stellen sollen nicht wieder den englischen Text anzeigen.</summary>
    [Fact]
    public void Oberflaeche_zeigt_nie_den_rohen_Text()
    {
        var app = Path.Combine(Path.GetDirectoryName(Hier())!, "..", "App");
        var treffer = Directory.GetFiles(app, "*.cs").Where(d => Regex.IsMatch(File.ReadAllText(d), @"\b(ex|e|Exception)\.Message\b|\{ex\}"));
        Assert.Empty(treffer);
        static string Hier([CallerFilePath] string p = "") => p;
    }
}
