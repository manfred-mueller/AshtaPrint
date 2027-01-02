using System.Net.WebSockets;
using System.Text.Json;

namespace AshtaPrint.Kern;

public enum DisplayBefehl { Ausschalten, Gut, Schlecht, Foto }

/// <summary>
/// Hört auf das Menü „AshtaPrint“ am Display des Druckers. Das gibt es nur mit einer angepassten Marlin-Firmware. Ein Menüpunkt
/// schickt eine Zeile wie „//action:ashtaprint foto“ an OctoPrint. Dort steht sie im Terminal, und OctoPrint reicht sie über
/// seine Push-Schnittstelle weiter. Ob die Firmware passt, verrät ihre Antwort auf M115: „//action:ashtaprint version 1“.
/// Ohne diese Antwort passiert nichts weiter.
/// </summary>
public sealed class Druckerdisplay(OctoPrintClient pi)
{
    public const string Marke = "//action:ashtaprint";
    /// <summary>So viele Zeichen passen in eine Zeile des Displays.</summary>
    public const int Breite = 20;
    /// <summary>War der PC im Ruhezustand, kommen alte Meldungen verspätet an. Ausgeschaltet oder fotografiert wird dann nicht mehr.</summary>
    private static readonly TimeSpan ZuAlt = TimeSpan.FromSeconds(30);
    private const int GroessteNachricht = 16 * 1024 * 1024;

    private bool _verbunden, _druckerDa, _gefragt;
    private double? _uhr;   // kleinster bisher gesehener Abstand zwischen der Uhr hier und der vom Pi

    /// <summary>Fassung der Schnittstelle in der Firmware. Null, solange keine passende erkannt ist.</summary>
    public int? Version { get; private set; }
    /// <summary>Rechte, die dem Benutzer in OctoPrint fehlen.</summary>
    public IReadOnlyList<string> FehlendeRechte { get; private set; } = [];

    public event Action<DisplayBefehl>? Gewaehlt;

    /// <summary>Nur für Tests.</summary>
    public Func<TimeSpan, CancellationToken, Task> Warte { get; init; } = Task.Delay;
    /// <summary>Zählt auch im Ruhezustand weiter und springt nicht, wenn die Uhr gestellt wird.</summary>
    public Func<double> Sekunden { get; init; } = () => Environment.TickCount64 / 1000.0;

    public string Stand =>
        !_verbunden ? "AshtaPrint ist gerade nicht mit OctoPrint verbunden."
        : FehlendeRechte.Count > 0 ? $"AshtaPrint kann das Menü am Drucker nicht nutzen. Dem Benutzer, mit dem es verbunden ist, fehlt in OctoPrint: {string.Join(" und ", FehlendeRechte)}."
        : Version is { } v ? $"Das Menü „AshtaPrint“ am Drucker ist erkannt (Fassung {v}) und verbunden."
        : !_druckerDa ? "OctoPrint ist gerade nicht mit dem Drucker verbunden."
        : "Die Firmware im Drucker hat kein Menü „AshtaPrint“, oder der Drucker hat noch nicht geantwortet. Alles andere in AshtaPrint geht wie gewohnt.";

    /// <summary>Was eine Zeile aus dem Terminal bedeutet. Beides null, wenn sie nicht vom Menü stammt.</summary>
    public static (int? Version, DisplayBefehl? Befehl) Lesen(string zeile)
    {
        // OctoPrint 2 schreibt „<<< “ vor Zeilen vom Drucker, ältere „Recv: “. Gesendetes („>>> “) zählt nicht.
        var t = zeile.StartsWith("<<<") ? zeile[3..] : zeile.StartsWith("Recv:") ? zeile[5..] : null;
        if (t?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is not [Marke, .. var w]) return default;
        return w switch
        {
            ["version", var v] when int.TryParse(v, out int n) && n > 0 => (n, null),
            ["ausschalten"] => (null, DisplayBefehl.Ausschalten),
            ["gut"] => (null, DisplayBefehl.Gut),
            ["schlecht"] => (null, DisplayBefehl.Schlecht),
            ["foto"] => (null, DisplayBefehl.Foto),
            _ => default,
        };
    }

    /// <summary>Bleibt bis zum Abbruch verbunden und verbindet sich nach Störungen neu.</summary>
    public async Task LaufenAsync(CancellationToken ct)
    {
        int pause = 5;
        while (!ct.IsCancellationRequested)
        {
            try { await HoerenAsync(() => pause = 5, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { /* Netz weg, Pi aus, OctoPrint startet neu: gleich noch einmal. */ }
            catch (Exception) { return; }
            finally { (_verbunden, _druckerDa, _gefragt, Version, _uhr) = (false, false, false, null, null); }
            try { await Warte(TimeSpan.FromSeconds(pause), ct); } catch (OperationCanceledException) { return; }
            pause = Math.Min(pause * 2, 60);
        }
    }

    private async Task HoerenAsync(Action steht, CancellationToken ct)
    {
        using var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        ws.Options.KeepAliveTimeout = TimeSpan.FromSeconds(20);
        var sitzung = await pi.AnmeldenAsync(ct);
        using (var frist = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            frist.CancelAfter(TimeSpan.FromSeconds(15));
            await ws.ConnectAsync(pi.PushAdresse, frist.Token);
        }
        // Erst die Auswahl, dann die Anmeldung, sonst schickt OctoPrint zuerst das ganze Terminal.
        await SendenAsync(new { subscribe = new { state = new { logs = Marke, messages = false }, plugins = Array.Empty<string>(), events = Array.Empty<string>() } });
        await SendenAsync(new { throttle = 2 });
        await AnmeldenAsync(sitzung);
        _verbunden = true;
        steht();

        var puffer = new byte[16 * 1024];
        using var nachricht = new MemoryStream();
        while (true)
        {
            var r = await ws.ReceiveAsync(puffer, ct);
            if (r.MessageType == WebSocketMessageType.Close) return;
            nachricht.Write(puffer, 0, r.Count);
            if (nachricht.Length > GroessteNachricht) return;
            if (!r.EndOfMessage) continue;
            JsonDocument d;
            try { d = JsonDocument.Parse(nachricht.GetBuffer().AsMemory(0, (int)nachricht.Length)); }
            catch (JsonException) { nachricht.SetLength(0); continue; }
            using (d)
            {
                // Sitzung abgelaufen oder Rechte geändert.
                if (d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("reauthRequired", out _))
                    await AnmeldenAsync(await pi.AnmeldenAsync(ct));
                else await AuswertenAsync(d.RootElement, ct);
            }
            nachricht.SetLength(0);
        }

        Task SendenAsync(object was) => ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(was), WebSocketMessageType.Text, true, ct);
        async Task AnmeldenAsync(Sitzung s)
        {
            FehlendeRechte = s.Fehlt(("MONITOR_TERMINAL", "„Terminal“"), ("CONTROL", "„Steuerung“ (Control)"));
            _gefragt = false;
            await SendenAsync(new { auth = $"{s.Benutzer}:{s.Kennung}" });
        }
    }

    /// <summary>Eine Nachricht von OctoPrint. Öffentlich nur für Tests.</summary>
    public async Task AuswertenAsync(JsonElement e, CancellationToken ct = default)
    {
        if (e.ValueKind != JsonValueKind.Object) return;
        bool frisch = e.TryGetProperty("current", out var n);
        // „history“ enthält die letzten 300 Zeilen von vor der Verbindung. Daraus wird nie ein Befehl.
        if ((!frisch && !e.TryGetProperty("history", out n)) || n.ValueKind != JsonValueKind.Object) return;

        double alter = 0;
        if (n.TryGetProperty("serverTime", out var z) && z.ValueKind == JsonValueKind.Number)
        {
            double abstand = Sekunden() - z.GetDouble();
            _uhr = _uhr is { } u ? Math.Min(u, abstand) : abstand;
            alter = abstand - _uhr.Value;
        }

        if (n.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.Object && s.TryGetProperty("flags", out var f)
            && f.ValueKind == JsonValueKind.Object && f.TryGetProperty("operational", out var o))
        {
            _druckerDa = o.ValueKind == JsonValueKind.True;
            // Beim nächsten Verbinden kann eine andere Firmware im Drucker sein.
            if (!_druckerDa) (Version, _gefragt) = (null, false);
        }

        if (frisch && n.TryGetProperty("logs", out var logs) && logs.ValueKind == JsonValueKind.Array)
            foreach (var l in logs.EnumerateArray())
            {
                if (l.ValueKind != JsonValueKind.String) continue;
                var (version, befehl) = Lesen(l.GetString()!);
                if (version is not null) { if (_druckerDa) Version = version; }
                // Nur eine erkannte Firmware darf etwas auslösen.
                else if (befehl is { } b && Version is not null
                    && !(b is DisplayBefehl.Ausschalten or DisplayBefehl.Foto && alter > ZuAlt.TotalSeconds)) Gewaehlt?.Invoke(b);
            }

        if (_druckerDa && Version is null && !_gefragt && FehlendeRechte.Count == 0)
        {
            _gefragt = true;
            try { await pi.DruckerbefehlAsync(ct, "M115"); }
            catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or InvalidOperationException) { _gefragt = false; }
        }
    }

    /// <summary>Kurzer Text in der Statuszeile am Drucker. Tut nichts, wenn die Firmware nicht passt.</summary>
    public async Task ZeigenAsync(string text, CancellationToken ct = default)
    {
        if (Version is null) return;
        try { await pi.DruckerbefehlAsync(ct, "M117 " + text); }
        catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or InvalidOperationException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        { /* Die Rückmeldung am Display ist nur eine Zugabe. */ }
    }

    private int? _letzteMinuten;
    private double _gesendet;

    /// <summary>Fortschritt und Restzeit fürs Display, höchstens einmal je Minute und nur bei Änderung. Andere Werte darf hier niemand übergeben, siehe Restzeit.FuersDisplay.</summary>
    public async Task RestzeitAsync(double? prozent, TimeSpan? rest, bool druckt, CancellationToken ct = default)
    {
        if (!druckt) { _letzteMinuten = null; return; }
        if (Version is null || prozent is not { } p || rest is not { } r) return;
        int minuten = (int)Math.Clamp(Math.Ceiling(r.TotalMinutes), 0, 99 * 60);
        if (_letzteMinuten is { } l && (l == minuten || Sekunden() - _gesendet < 55)) return;
        (_letzteMinuten, _gesendet) = (minuten, Sekunden());
        try { await pi.DruckerbefehlAsync(ct, $"M73 P{(int)Math.Clamp(p, 0, 100)} R{minuten}"); }
        catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or InvalidOperationException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        { _letzteMinuten = null; }
    }
}

/// <summary>Anmeldung an der Push-Schnittstelle von OctoPrint.</summary>
public sealed record Sitzung(string Benutzer, string Kennung, IReadOnlyCollection<string> Rechte)
{
    public IReadOnlyList<string> Fehlt(params (string Schluessel, string Name)[] noetig) =>
        Rechte.Contains("ADMIN") ? [] : [.. noetig.Where(n => !Rechte.Contains(n.Schluessel)).Select(n => n.Name)];
}
