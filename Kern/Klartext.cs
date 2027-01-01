using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AshtaPrint.Kern;

/// <summary>
/// Macht aus jedem Fehler einen deutschen Satz. Die Texte von .NET sind immer englisch, auch unter deutschem Windows.
/// Nur diese Klasse darf deshalb <see cref="Exception.Message"/> in die Oberfläche bringen.
/// </summary>
public static class Klartext
{
    public static string Fuer(Exception ex) => ex switch
    {
        _ when IstEigener(ex) => ex.Message,
        AggregateException { InnerException: { } innen } => Fuer(innen),
        TargetInvocationException { InnerException: { } innen } => Fuer(innen),
        // Alle anderen Gegenstellen (Kamera, Shelly, Gemini) melden ihre Netzfehler schon selbst auf Deutsch.
        OperationCanceledException or TimeoutException => "OctoPrint hat nicht rechtzeitig geantwortet.",
        HttpRequestException h => Netz(h),
        SocketException => "OctoPrint ist nicht erreichbar. Ist der Pi eingeschaltet und im selben Netz?",
        JsonException => "Die Daten sind beschädigt oder haben eine unbekannte Form.",
        FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException => "Die Datei oder der Ordner ist nicht mehr da.",
        PathTooLongException => "Der Dateiname oder der Pfad ist zu lang.",
        EndOfStreamException or InvalidDataException => "Die Datei ist beschädigt oder unvollständig.",
        UnauthorizedAccessException => "Windows erlaubt den Zugriff nicht. Vielleicht ist die Datei schreibgeschützt oder gehört einem anderen Benutzer.",
        HttpIOException => "Die Verbindung zu OctoPrint ist abgerissen.",
        IOException io => Datei(io),
        OutOfMemoryException => "Der Arbeitsspeicher reicht nicht, oder das Bild hat ein unbekanntes Format.",
        // Diesen Text liefert Windows, also in der Sprache von Windows.
        System.ComponentModel.Win32Exception w => w.Message,
        _ when ex.GetType().Name == "WebView2RuntimeNotFoundException" => "Auf diesem PC fehlt WebView2 von Microsoft. Windows Update oder die Seite von Microsoft liefert es nach.",
        ExternalException e => $"Windows meldet den Fehler 0x{e.ErrorCode:X8}.",
        _ => $"Es ist ein unerwarteter Fehler aufgetreten ({ex.GetType().Name}).",
    };

    /// <summary>True, wenn es beim nächsten Versuch wieder klappen kann.</summary>
    public static bool IstVoruebergehend(Exception ex) =>
        ex is OperationCanceledException or TimeoutException or SocketException or HttpIOException
        || ex is HttpRequestException h && (h.StatusCode is null || (int)h.StatusCode >= 500);

    /// <summary>
    /// Stammt der Text von AshtaPrint? Das gilt für eigene Fehlerklassen und für allgemeine Klassen, wenn AshtaPrint selbst sie
    /// geworfen hat. Wirft .NET dieselbe Klasse, liegt die Wurfstelle in einer anderen Assembly.
    /// </summary>
    private static bool IstEigener(Exception ex)
    {
        if (Eigen(ex.GetType().Assembly)) return true;
        return ex.GetType() is var t && (t == typeof(InvalidOperationException) || t == typeof(ArgumentException) || t == typeof(IOException) || t == typeof(UnauthorizedAccessException))
            && ex.TargetSite?.Module.Assembly is { } wurf && Eigen(wurf);

        static bool Eigen(Assembly a) => a == typeof(Klartext).Assembly || a.GetName().Name == "AshtaPrint";
    }

    private static string Netz(HttpRequestException h) => h.StatusCode switch
    {
        HttpStatusCode.NotFound => "OctoPrint findet das nicht (Fehler 404). Vielleicht wurde es gelöscht, oder die Adresse stimmt nicht.",
        HttpStatusCode.Conflict => "OctoPrint kann das gerade nicht ausführen (Fehler 409). Vielleicht ist der Drucker nicht verbunden oder beschäftigt.",
        HttpStatusCode.TooManyRequests => "OctoPrint nimmt gerade keine weiteren Anfragen an (Fehler 429). Warte bitte kurz.",
        HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout =>
            $"Der Pi antwortet, aber OctoPrint läuft darauf gerade nicht (Fehler {(int)h.StatusCode}). Nach einem Neustart dauert das ein bis zwei Minuten.",
        { } s when (int)s >= 500 => $"In OctoPrint ist ein Fehler aufgetreten (Fehler {(int)s}).",
        { } s => $"OctoPrint hat die Anfrage abgelehnt (Fehler {(int)s}).",
        null => h.HttpRequestError switch
        {
            HttpRequestError.NameResolutionError => "Die Adresse wurde im Netz nicht gefunden. Ist der Pi eingeschaltet, und ist die Adresse richtig geschrieben?",
            HttpRequestError.SecureConnectionError => "Die verschlüsselte Verbindung zu OctoPrint klappt nicht. Versuch es mit http statt https.",
            HttpRequestError.ConnectionError or HttpRequestError.Unknown => "OctoPrint ist nicht erreichbar. Ist der Pi eingeschaltet und im selben Netz?",
            _ => "Die Verbindung zu OctoPrint ist abgerissen.",
        },
    };

    // Die unteren 16 Bit sind der Fehlercode von Windows.
    private static string Datei(IOException io) => (io.HResult & 0xFFFF) switch
    {
        32 or 33 => "Ein anderes Programm benutzt die Datei gerade.",
        39 or 112 => "Auf dem Datenträger ist kein Platz mehr.",
        19 => "Der Datenträger ist schreibgeschützt.",
        21 or 1167 => "Das Laufwerk ist nicht bereit. Ist es noch angeschlossen?",
        53 or 59 or 64 or 67 or 121 => "Das Netzlaufwerk ist nicht erreichbar.",
        80 or 183 => "Eine Datei mit diesem Namen gibt es schon.",
        _ => $"Die Datei ließ sich nicht lesen oder schreiben (Fehler 0x{io.HResult:X8}).",
    };
}
