using System.Globalization;
using System.Text;

namespace AshtaPrint.Kern;

/// <summary>Nach welcher Stelle in der Datei Cura wie viel Druckzeit erwartet. Cura schreibt das hinter jede Schicht (;TIME_ELAPSED).</summary>
public sealed class Zeitplan
{
    /// <summary>Größere Dateien werden für die Schätzung nicht vom Pi geholt.</summary>
    public const long GroessteDatei = 50 * 1024 * 1024;

    private readonly List<(long Ort, double Zeit)> _schichten = [(0, 0)];
    public double Gesamt { get; private set; }
    /// <summary>Die Datei sagt dem Drucker selbst, wie weit er ist.</summary>
    public bool HatM73 { get; private set; }

    /// <summary>Null, wenn die Datei keine solchen Angaben enthält.</summary>
    public static async Task<Zeitplan?> LesenAsync(Stream s, CancellationToken ct = default)
    {
        var plan = new Zeitplan();
        var zeile = new byte[64];   // Nur der Anfang jeder Zeile zählt.
        int n = 0;
        long ort = 0;
        var b = new byte[64 * 1024];
        for (int gelesen; (gelesen = await s.ReadAsync(b, ct)) > 0;)
            for (int i = 0; i < gelesen; i++)
            {
                ort++;
                if (b[i] != '\n') { if (n < zeile.Length) zeile[n++] = b[i]; continue; }
                plan.Zeile(zeile.AsSpan(0, n), ort);
                n = 0;
            }
        plan.Zeile(zeile.AsSpan(0, n), ort);
        if (plan._schichten.Count < 2) return null;
        plan.Gesamt = Math.Max(plan.Gesamt, plan._schichten[^1].Zeit);
        return plan;
    }

    private void Zeile(ReadOnlySpan<byte> z, long ort)
    {
        if (Wert(z, ";TIME_ELAPSED:"u8) is { } bisher) { if (bisher >= _schichten[^1].Zeit) _schichten.Add((ort, bisher)); }
        else if (z.StartsWith("M73 "u8)) HatM73 = true;
        else if (Gesamt == 0 && Wert(z, ";TIME:"u8) is { } gesamt) Gesamt = gesamt;

        static double? Wert(ReadOnlySpan<byte> z, ReadOnlySpan<byte> marke) => z.StartsWith(marke)
            && double.TryParse(Encoding.ASCII.GetString(z[marke.Length..]).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>Zeit in Sekunden, die Cura bis zu dieser Stelle erwartet. Innerhalb einer Schicht wird nach der Stelle geteilt.</summary>
    public double Bis(long stelle)
    {
        int i = _schichten.FindIndex(x => x.Ort > stelle);
        if (i < 0) return _schichten[^1].Zeit;
        if (i == 0) return 0;
        var (a, b) = (_schichten[i - 1], _schichten[i]);
        return a.Zeit + (b.Zeit - a.Zeit) * (stelle - a.Ort) / (b.Ort - a.Ort);
    }
}

/// <summary>
/// Schätzt, wie lange der laufende Druck noch dauert: Rest nach dem Zeitplan von Cura, angepasst an das echte Tempo.
/// Die Datei wird dafür einmal je Druck vom Pi gelesen. Ohne Zeitplan gilt die Schätzung von OctoPrint, die nur nach der
/// Dateigröße geht und bei ungleichen Schichten um Stunden danebenliegen kann.
/// </summary>
public sealed class Restzeit
{
    // So viel Verzug gilt als Aufheizen und Vermessen, nicht als langsamer Drucker.
    private const double Aufheizen = 6 * 60;
    // Am Anfang sagt das Tempo noch wenig. Bis hier wiegt die Vorhersage von Cura mehr.
    private const double Vertrauen = 20 * 60;
    private const int Versuche = 3;

    private OctoPrintClient? _client;
    private string? _pfad;
    private TimeSpan? _zuletzt;
    private int _versuch;

    /// <summary>Läuft im Hintergrund, damit die Statusanzeige nicht auf eine große Datei wartet.</summary>
    public Task<Zeitplan?>? Laden { get; private set; }

    /// <summary>
    /// Restzeit für das Display am Drucker. Null, wenn die Datei sie selbst schickt oder es keine eigene Schätzung gibt: OctoPrint
    /// übernimmt, was ans Display geht, und würde AshtaPrint sonst dessen eigene Werte zurückmelden.
    /// </summary>
    public TimeSpan? FuersDisplay { get; private set; }

    /// <summary>Restzeit, oder null, solange der Zeitplan noch geladen wird. So erscheint nicht erst eine andere Uhrzeit.</summary>
    public TimeSpan? Schaetzen(OctoPrintClient c, DruckStatus s, CancellationToken ct = default)
    {
        FuersDisplay = null;
        // Nach dem Druck vergessen: Unter demselben Namen kann danach eine andere Datei liegen.
        if (s.Zustand is not ("Printing" or "Pausing" or "Paused" or "Resuming")) { Vergessen(null, null); return s.Rest; }
        if (s is not { DateiOrt: "local", DateiPfad: { } pfad, Gedruckt: { } gedruckt, Position: { } stelle }) return s.Rest;
        // Läuft die Druckzeit rückwärts, hat derselbe Druck neu begonnen.
        if (pfad != _pfad || c != _client || gedruckt < _zuletzt) Vergessen(pfad, c);
        _zuletzt = gedruckt;

        if (Laden is null || (Laden.IsCompleted && !Laden.IsCompletedSuccessfully && _versuch < Versuche)) { _versuch++; Laden = HolenAsync(c, pfad, ct); }
        if (!Laden.IsCompleted) return null;
        if (!Laden.IsCompletedSuccessfully)
        {
            _ = Laden.Exception;
            return _versuch < Versuche ? null : s.Rest;
        }
        if (Laden.Result is not { } plan) return s.Rest;
        var rest = Rest(plan.Gesamt, plan.Bis(stelle), gedruckt.TotalSeconds);
        if (!plan.HatM73) FuersDisplay = rest;
        return rest;
    }

    private static async Task<Zeitplan?> HolenAsync(OctoPrintClient c, string pfad, CancellationToken ct)
    {
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
        frist.CancelAfter(TimeSpan.FromMinutes(2));
        return await Task.Run(() => c.ZeitplanAsync(pfad, frist.Token), frist.Token);
    }

    private void Vergessen(string? pfad, OctoPrintClient? c) => (_pfad, _client, Laden, _zuletzt, _versuch) = (pfad, c, null, null, 0);

    /// <summary>Rest nach Cura mal echtes Tempo. Alle Angaben in Sekunden.</summary>
    public static TimeSpan Rest(double gesamt, double bisher, double gedruckt)
    {
        double aufheizen = Math.Clamp(gedruckt - bisher, 0, Aufheizen);
        double tempo = Math.Clamp((gedruckt - aufheizen + Vertrauen) / (bisher + Vertrauen), 0.5, 3);
        return TimeSpan.FromSeconds(Math.Max(0, gesamt - bisher) * tempo);
    }

    /// <summary>Text hinter dem Fortschritt, zum Beispiel „, noch etwa 2 h 50 min   |   Fertig gegen 18:15 Uhr (geschätzt)“. Beide Angaben passen zusammen.</summary>
    public static string Text(TimeSpan? rest, bool druckt, DateTime jetzt)
    {
        if (rest is not { } r) return "";
        // Auf fünf Minuten, damit die Uhrzeit nicht dauernd springt. Kurz vor Schluss genau.
        long raster = TimeSpan.FromMinutes(r > TimeSpan.FromMinutes(10) ? 5 : 1).Ticks;
        jetzt = new DateTime(jetzt.Ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute);
        var fertig = new DateTime(((jetzt + r).Ticks + raster / 2) / raster * raster);
        var text = $", noch etwa {Regeln.Zeit(fertig - jetzt)}";
        if (!druckt) return text;   // In einer Pause steht das Ende nicht fest.
        int tage = (fertig.Date - jetzt.Date).Days;
        return text + $"   |   Fertig {(tage == 0 ? "" : tage == 1 ? "morgen " : $"am {fertig:dd.MM.} ")}gegen {fertig:HH:mm} Uhr (geschätzt)";
    }
}
