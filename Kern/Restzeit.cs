using System.Text;

namespace AshtaPrint.Kern;

/// <summary>
/// Schätzt, wie lange der laufende Druck noch dauert. Cura schreibt nach jeder Schicht die bis dahin vorhergesagte Zeit in die Datei
/// (;TIME_ELAPSED). Aus der Stelle, an der OctoPrint gerade ist, ergibt sich so der Rest nach Cura, angepasst an das echte Tempo.
/// Ohne diese Angaben gilt die Schätzung von OctoPrint. Vom Pi kommt nur alle paar Minuten ein kleines Stück der Datei.
/// </summary>
public sealed class Restzeit
{
    private const int Umkreis = 512 * 1024;
    private static readonly TimeSpan Abstand = TimeSpan.FromMinutes(3);
    // So viel Verzug gilt als Aufheizen und Vermessen, nicht als langsamer Drucker.
    private const double Aufheizen = 6 * 60;
    // Am Anfang sagt das Tempo noch wenig. Bis hier wiegt die Vorhersage von Cura mehr.
    private const double Vertrauen = 20 * 60;

    private string? _pfad;
    private TimeSpan? _gesamt;
    private (TimeSpan Dauer, TimeSpan Gedruckt)? _schaetzung;
    private TimeSpan? _zuletzt;
    private int _fehlschlaege;

    public async Task<TimeSpan?> SchaetzenAsync(OctoPrintClient c, DruckStatus s, CancellationToken ct = default)
    {
        // Nach dem Druck vergessen: Unter demselben Namen kann danach eine andere Datei liegen.
        if (s.Zustand is not ("Printing" or "Pausing" or "Paused" or "Resuming")) { Vergessen(null); return s.Rest; }
        if (s is not { DateiOrt: "local", DateiPfad: { } pfad, Gedruckt: { } gedruckt, Position: { } stelle }) return s.Rest;
        // Läuft die Druckzeit rückwärts, hat derselbe Druck neu begonnen.
        if (pfad != _pfad || gedruckt < _zuletzt) Vergessen(pfad);

        if (_fehlschlaege < 3 && (_zuletzt is null || gedruckt - _zuletzt >= Abstand))
        {
            _zuletzt = gedruckt;
            try
            {
                _gesamt ??= await c.VorhersageAsync(pfad, ct);
                long von = Math.Max(0, stelle - Umkreis);
                if (_gesamt is not { } gesamt || await c.StueckAsync(pfad, von, 2 * Umkreis, ct) is not { } stueck) _fehlschlaege = 3;   // nicht aus Cura oder keine Teilabrufe
                else if (Vorhergesagt(stueck, von, stelle, stueck.Length < 2 * Umkreis ? gesamt.TotalSeconds : null) is { } bisher)
                {
                    _schaetzung = (Rest(gesamt.TotalSeconds, bisher, gedruckt.TotalSeconds), gedruckt);
                    _fehlschlaege = 0;
                }
                else if (_schaetzung is null) _fehlschlaege++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { _fehlschlaege++; }
        }
        if (_schaetzung is not { } e) return s.Rest;
        var rest = e.Dauer - (gedruckt - e.Gedruckt);
        return rest > TimeSpan.Zero ? rest : TimeSpan.Zero;
    }

    private void Vergessen(string? pfad) => (_pfad, _gesamt, _schaetzung, _zuletzt, _fehlschlaege) = (pfad, null, null, null, 0);

    /// <summary>
    /// Zeit, die Cura bis zu dieser Stelle vorhersagt, in Sekunden. Zwischen zwei Schichtenden wird nach der Stelle in der Datei geteilt.
    /// </summary>
    /// <param name="ende">Gesamtzeit, wenn das Stück bis zum Ende der Datei reicht.</param>
    public static double? Vorhergesagt(ReadOnlySpan<byte> stueck, long von, long stelle, double? ende)
    {
        ReadOnlySpan<byte> marke = "\n;TIME_ELAPSED:"u8;
        (long Ort, double Zeit)? davor = von == 0 ? (0, 0) : null, danach = null;
        for (int i = 0; danach is null;)
        {
            int n = stueck[i..].IndexOf(marke);
            if (n < 0) break;
            i += n + marke.Length;
            var zahl = stueck[i..];
            int zeilenende = zahl.IndexOf((byte)'\n');
            if (zeilenende < 0) break;   // am Rand abgeschnitten
            if (!double.TryParse(Encoding.ASCII.GetString(zahl[..zeilenende]).Trim(), System.Globalization.CultureInfo.InvariantCulture, out var zeit)) continue;
            if (von + i <= stelle) davor = (von + i, zeit); else danach = (von + i, zeit);
        }
        // Eine Datei ohne solche Angaben gibt keine Auskunft.
        if (danach is null && davor is null or { Ort: 0 }) return null;
        if (danach is null && ende is { } e && von + stueck.Length > stelle) danach = (von + stueck.Length, e);
        if (davor is not { } a) return danach?.Zeit;
        if (danach is not { } b) return a.Zeit;
        return a.Zeit + (b.Zeit - a.Zeit) * (stelle - a.Ort) / (b.Ort - a.Ort);
    }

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
