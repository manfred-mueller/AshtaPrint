using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AshtaPrint.Kern;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AshtaCam.Kern;

/// <summary>
/// Liefert die Oberfläche für die Webansicht, im eigenen Fenster wie im Tab von AshtaPrint.
/// Erreichbar ist sie nur auf diesem PC und nur mit einem Kennwort im Pfad, das bei jedem Start neu ist.
/// </summary>
public sealed class Server : IAsyncDisposable
{
    private readonly WebApplication _app;
    public Uri Seite { get; private set; } = null!;

    private Server(WebApplication app) => _app = app;

    /// <param name="bilder">Ordner für gespeicherte Einzelbilder.</param>
    public static async Task<Server> StartenAsync(Zentrale zentrale, string bilder)
    {
        var b = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = AppContext.BaseDirectory });
        b.Logging.ClearProviders();
        b.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 20 * 1024 * 1024;
            k.Listen(IPAddress.Loopback, 0, l => l.Protocols = HttpProtocols.Http1);
        });
        var app = b.Build();
        var s = new Server(app);
        var pfad = "/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "/";
        app.Run(async c =>
        {
            var h = c.Response.Headers;
            h.CacheControl = "no-store";
            h.XContentTypeOptions = "nosniff";
            h["Referrer-Policy"] = "no-referrer";
            h.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; media-src blob:; connect-src 'self' ws://127.0.0.1:*; base-uri 'none'; form-action 'none'";
            // Der Rechnername schützt zusätzlich davor, dass eine fremde Seite ihren eigenen Namen auf 127.0.0.1 umbiegt.
            var weg = c.Request.Path.Value ?? "";
            if (c.Request.Host.Value != s.Seite.Authority || !weg.StartsWith(pfad, StringComparison.Ordinal)) { c.Response.StatusCode = 404; return; }
            weg = weg[pfad.Length..];
            if (weg.StartsWith("api/", StringComparison.Ordinal)) await ApiAsync(c, weg[4..], zentrale, bilder);
            else await DateiAsync(c, weg.Length == 0 ? "index.html" : weg);
        });
        await app.StartAsync();
        var adresse = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        s.Seite = new Uri(adresse + pfad);
        return s;
    }

    private static async Task DateiAsync(HttpContext c, string name)
    {
        await using var d = typeof(Server).Assembly.GetManifestResourceStream("ui/" + name);
        if (d is null || c.Request.Method != "GET") { c.Response.StatusCode = 404; return; }
        c.Response.ContentType = Path.GetExtension(name) switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".css" => "text/css; charset=utf-8", ".woff2" => "font/woff2", _ => "text/plain; charset=utf-8" };
        await d.CopyToAsync(c.Response.Body, c.RequestAborted);
    }

    private sealed record Anfrage(string[]? Ids, string? Id, string? Was, string? Wert, Einrichtung? Werte, bool Neustart, string? Art, string? Name, string? Adresse, string? Benutzer, string? Passwort, Bereich? Zuschnitt, Bereich[]? Verdeckt);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task ApiAsync(HttpContext c, string was, Zentrale z, string bilder)
    {
        try
        {
            object? antwort;
            if (was == "zustand" && c.Request.Method == "GET") antwort = await z.ZustandAsync();
            else if (c.Request.Method != "POST") { c.Response.StatusCode = 404; return; }
            else if (was == "einzelbild") antwort = await BildAsync(c, bilder);
            else
            {
                var a = await c.Request.ReadFromJsonAsync<Anfrage>(Json, c.RequestAborted) ?? throw new Meldung("Leere Anfrage.");
                switch (was)
                {
                    case "schalten": antwort = await z.SchaltenAsync(a.Ids ?? [], a.Was ?? "", a.Wert ?? ""); break;
                    case "neustart": antwort = await z.NeustartAsync(a.Ids ?? []); break;
                    case "einrichten": _ = z.EinrichtenAsync(a.Ids ?? [], a.Werte ?? throw new Meldung("Es ist nichts angehakt."), a.Neustart); antwort = true; break;
                    case "suchen": antwort = await z.SuchenAsync(c.RequestAborted); break;
                    case "speichern":
                        if (!Enum.TryParse<Art>(a.Art, out var art)) throw new Meldung("Unbekannte Art.");
                        antwort = await z.SpeichernAsync(a.Id, art, a.Name ?? "", a.Adresse ?? "", a.Benutzer ?? "", a.Passwort, c.RequestAborted);
                        break;
                    case "drehen": z.Drehen(a.Id ?? ""); antwort = true; break;
                    case "zuschneiden": z.Zuschneiden(a.Id ?? "", a.Zuschnitt, a.Verdeckt ?? []); antwort = true; break;
                    case "entfernen": z.Entfernen(a.Id ?? ""); antwort = true; break;
                    default: c.Response.StatusCode = 404; return;
                }
            }
            await c.Response.WriteAsJsonAsync(antwort, Json, c.RequestAborted);
        }
        catch (OperationCanceledException) when (c.RequestAborted.IsCancellationRequested) { }
        catch (Exception ex)
        {
            c.Response.StatusCode = ex is Meldung ? 400 : 500;
            var text = ex switch
            {
                Meldung => ex.Message,
                JsonException when was == "zustand" => "Die Kameraliste ist beschädigt. Die Datei bleibt unverändert.",
                IOException or UnauthorizedAccessException => "Eine Datei ließ sich nicht lesen oder schreiben: " + ex.Message,
                _ => "Unerwarteter Fehler: " + ex.Message,
            };
            await c.Response.WriteAsJsonAsync(new { fehler = text, anmeldung = ex is AnmeldungNoetig }, Json);
        }
    }

    private static async Task<string> BildAsync(HttpContext c, string ordner)
    {
        using var m = new MemoryStream();
        await c.Request.Body.CopyToAsync(m, c.RequestAborted);
        var bild = m.ToArray();
        if (bild is not [0xFF, 0xD8, 0xFF, ..]) throw new Meldung("Das ist kein Bild.");
        var name = string.Concat((c.Request.Query["name"].ToString() is { Length: > 0 } n ? n : "Kamera").Select(z => char.IsLetterOrDigit(z) || z is ' ' or '-' or '_' ? z : '_')).Trim();
        Directory.CreateDirectory(ordner);
        var basis = Path.Combine(ordner, $"{name} {DateTime.Now:yyyy-MM-dd HH-mm-ss}");
        for (int i = 1; ; i++)
        {
            var datei = basis + (i == 1 ? "" : $" ({i})") + ".jpg";
            try
            {
                await using var d = new FileStream(datei, FileMode.CreateNew);
                await d.WriteAsync(bild);
                return datei;
            }
            catch (IOException) when (File.Exists(datei) && i < 100) { }
        }
    }

    public async ValueTask DisposeAsync()
    {
        using var frist = new CancellationTokenSource(1000);
        try { await _app.StopAsync(frist.Token); } catch (OperationCanceledException) { }
        await _app.DisposeAsync();
    }
}
