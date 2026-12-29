using System.Net;

namespace AshtaPrint.Kern;

/// <summary>Bereich im Bild als Anteile von 0 bis 1, damit er bei jeder Auflösung passt.</summary>
public sealed record Bereich(double X, double Y, double Breite, double Hoehe)
{
    /// <summary>Aus zwei Ecken, auf das Bild begrenzt. Null, wenn kaum etwas übrig bleibt.</summary>
    public static Bereich? Aus(double x1, double y1, double x2, double y2)
    {
        double l = Math.Clamp(Math.Min(x1, x2), 0, 1), r = Math.Clamp(Math.Max(x1, x2), 0, 1);
        double o = Math.Clamp(Math.Min(y1, y2), 0, 1), u = Math.Clamp(Math.Max(y1, y2), 0, 1);
        return r - l < 0.01 || u - o < 0.01 ? null : new(l, o, r - l, u - o);
    }

    /// <summary>Derselbe Ausschnitt, nachdem das Bild um 90° im Uhrzeigersinn gedreht wurde.</summary>
    public Bereich Gedreht() => new(Math.Clamp(1 - Y - Hoehe, 0, 1), X, Hoehe, Breite);

    /// <summary>In Bildpunkten, nach außen gerundet: Beim Ausblenden bleibt so kein Rand sichtbar.</summary>
    public (int X, int Y, int Breite, int Hoehe) Punkte(int breite, int hoehe)
    {
        // Der kleine Abzug fängt Rechenungenauigkeit wie 0,30000000000000004 auf.
        const double e = 1e-6;
        int l = Math.Clamp((int)Math.Floor(X * breite + e), 0, breite - 1), o = Math.Clamp((int)Math.Floor(Y * hoehe + e), 0, hoehe - 1);
        int r = Math.Clamp((int)Math.Ceiling((X + Breite) * breite - e), l + 1, breite), u = Math.Clamp((int)Math.Ceiling((Y + Hoehe) * hoehe - e), o + 1, hoehe);
        return (l, o, r - l, u - o);
    }
}

/// <summary>Eine Kamera und wie ihr Bild bearbeitet wird. Ohne Adresse ist es die Kamera aus OctoPrint.</summary>
public sealed record KameraEinstellung
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "";
    public string Adresse { get; init; } = "";
    /// <summary>Freiwillig: Adresse des Livebilds, meist rtsp.</summary>
    public string Livebild { get; init; } = "";
    public string Benutzer { get; init; } = "";
    /// <summary>Für das Windows-Konto verschlüsselt.</summary>
    public string PasswortGeschuetzt { get; init; } = "";
    /// <summary>Vierteldrehungen im Uhrzeigersinn, vor dem Zuschneiden.</summary>
    public int Drehung { get; init; }
    public Bereich? Zuschnitt { get; init; }
    public IReadOnlyList<Bereich> Verdeckt { get; init; } = [];

    public const string OctoPrintId = "octoprint";
    public static KameraEinstellung OctoPrint { get; } = new() { Id = OctoPrintId, Name = "OctoPrint-Kamera" };
    [System.Text.Json.Serialization.JsonIgnore] public bool IstOctoPrint => Id == OctoPrintId;

    /// <summary>Bei der OctoPrint-Kamera nennt OctoPrint selbst die Adresse.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool HatLivebild => IstOctoPrint || Livebild.Length > 0;

    /// <summary>Dreht das Bild weiter. Zuschnitt und verdeckte Bereiche bleiben an derselben Stelle im Motiv.</summary>
    public KameraEinstellung Weitergedreht() => this with
    { Drehung = (Drehung + 1) % 4, Zuschnitt = Zuschnitt?.Gedreht(), Verdeckt = [.. Verdeckt.Select(b => b.Gedreht())] };

    public override string ToString() => Name;
}

/// <summary>Holt ein Einzelbild von einer Netzwerkkamera.</summary>
public static class Kameraabruf
{
    /// <summary>Prüft die eingegebene Adresse und trennt Zugangsdaten ab, die vor dem Rechnernamen stehen.</summary>
    public static (Uri Adresse, string? Benutzer, string? Passwort) Lesen(string eingabe)
    {
        var t = eingabe.Trim();
        if (t.StartsWith("rtsp:", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Das ist die Adresse des Livebilds. Gebraucht wird die Adresse für ein Einzelbild, oft „Snapshot“ genannt. Sie beginnt mit http.");
        if (!t.Contains("://")) t = "http://" + t;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.Host.Length == 0)
            throw new ArgumentException("Die Bildadresse ist ungültig. Sie sieht zum Beispiel so aus: http://192.168.178.60/snapshot.jpg");
        if (u.UserInfo.Length == 0) return (u, null, null);
        var teile = u.UserInfo.Split(':', 2);
        return (new UriBuilder(u) { UserName = "", Password = "" }.Uri, Uri.UnescapeDataString(teile[0]), teile.Length > 1 ? Uri.UnescapeDataString(teile[1]) : "");
    }

    /// <summary>Prüft die Adresse des Livebilds, bevor sie an VLC oder go2rtc geht.</summary>
    public static Uri LivebildLesen(string eingabe)
    {
        if (!Uri.TryCreate(eingabe.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("rtsp" or "rtsps" or "http" or "https") || u.Host.Length == 0)
            throw new ArgumentException("Die Adresse des Livebilds ist ungültig. Sie beginnt meist mit rtsp:// und steht in der Anleitung der Kamera.");
        if (u.UserInfo.Length > 0) throw new ArgumentException("Lass Benutzer und Passwort in der Adresse des Livebilds bitte weg. Dafür gibt es eigene Felder.");
        return u;
    }

    /// <summary>
    /// Adresse mit Zugangsdaten für go2rtc. Sie enthält das Passwort und darf nur im Arbeitsspeicher stehen.
    /// Das Ergebnis passt unverändert in eine YAML-Zeichenkette mit doppelten Anführungszeichen.
    /// </summary>
    public static string LivebildMitZugang(Uri adresse, string benutzer, string passwort)
    {
        // Hinter „#“ stünden Optionen für go2rtc, die gehören nicht zur Kamera.
        var ohne = adresse.AbsoluteUri.Split('#')[0].Replace("\\", "%5C").Replace("\"", "%22").Replace("$", "%24");
        if (benutzer.Length == 0) return ohne;
        int i = ohne.IndexOf("://", StringComparison.Ordinal) + 3;
        return ohne[..i] + Uri.EscapeDataString(benutzer) + ":" + Uri.EscapeDataString(passwort) + "@" + ohne[i..];
    }

    public static async Task<byte[]> HolenAsync(Uri adresse, string benutzer, string passwort, CancellationToken ct = default, TimeSpan? hoechstens = null)
    {
        using var h = new HttpClientHandler();
        if (benutzer.Length > 0)
        {
            // Nur für genau diesen Rechner, damit eine Weiterleitung die Zugangsdaten nicht woanders hinträgt.
            var ziel = new Uri(adresse.GetLeftPart(UriPartial.Authority));
            var zugang = new NetworkCredential(benutzer, passwort);
            h.Credentials = new CredentialCache { { ziel, "Digest", zugang }, { ziel, "Basic", zugang } };
        }
        using var http = new HttpClient(h) { Timeout = hoechstens ?? TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 20 * 1024 * 1024 };
        try
        {
            using var r = await http.GetAsync(adresse, HttpCompletionOption.ResponseHeadersRead, ct);
            if (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new InvalidOperationException(benutzer.Length > 0 ? "Die Kamera lehnt Benutzer oder Passwort ab." : "Die Kamera verlangt Benutzer und Passwort.");
            if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"Die Kamera antwortet mit Fehler {(int)r.StatusCode}. Stimmt die Bildadresse?");
            if (r.Content.Headers.ContentType?.MediaType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) == true)
                throw new InvalidOperationException("Diese Adresse liefert ein Livebild. Gebraucht wird die Adresse für ein Einzelbild, oft „Snapshot“ genannt.");
            await r.Content.LoadIntoBufferAsync(20 * 1024 * 1024, ct).WaitAsync(http.Timeout, ct);
            var bild = await r.Content.ReadAsByteArrayAsync(ct);
            return Kamera.IstBild(bild) ? bild : throw new InvalidOperationException("Unter dieser Adresse kommt kein Bild im Format JPG oder PNG. Manchmal ist es eine Webseite, die das Bild nur zeigt.");
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(ex.HttpRequestError == HttpRequestError.SecureConnectionError
                ? "Die verschlüsselte Verbindung zur Kamera klappt nicht, oft wegen eines selbst erstellten Zertifikats. Versuch es mit http statt https."
                : "Die Kamera ist nicht erreichbar. Ist sie eingeschaltet und im selben Netz?", ex);
        }
        catch (Exception ex) when (ex is TimeoutException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        { throw new InvalidOperationException("Die Kamera antwortet nicht rechtzeitig.", ex); }
    }
}
