using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace AshtaCam.Kern;

/// <param name="Adresse">yi: Rechner. netz: Adresse des ONVIF-Dienstes.</param>
public sealed record Fund(Art Art, string Name, string Rechner, string Adresse, bool Passwort);

/// <summary>Findet Kameras im eigenen Netz: yi-hack durch Nachfragen bei jedem Gerät, andere über ONVIF.</summary>
public static class Suche
{
    public static async Task<IReadOnlyList<Fund>> StartenAsync(CancellationToken ct)
    {
        var eigene = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && Privat(a)).Distinct().ToList();
        // Nur die 254 Nachbarn jeder eigenen Adresse, auch wenn das Netz größer ist.
        var nachbarn = eigene.SelectMany(a => Enumerable.Range(1, 254).Select(i => { var b = a.GetAddressBytes(); b[3] = (byte)i; return new IPAddress(b); })).Distinct();
        var onvif = OnvifAsync(eigene, ct);
        var yi = await YiAsync(nachbarn.Select(a => a.ToString()), ct);
        var bekannt = yi.ToDictionary(f => f.Rechner);
        var gemeldet = await onvif;
        // Wer sich über ONVIF gemeldet hat, ist sicher da. Kameras im WLAN antworten im ersten Durchgang manchmal zu langsam, daher in Ruhe noch einmal.
        foreach (var f in await YiAsync(gemeldet.Select(f => f.Rechner).Where(r => !bekannt.ContainsKey(r)), ct, geduldig: true)) bekannt[f.Rechner] = f;
        // Den Namen kennt ONVIF auch dann, wenn die Weboberfläche ein Passwort will.
        var namen = gemeldet.ToDictionary(f => f.Rechner, f => f.Name);
        return [.. bekannt.Values.Select(f => f.Name.Length == 0 && namen.TryGetValue(f.Rechner, out var n) ? f with { Name = n } : f)
            .Concat(gemeldet.Where(f => !bekannt.ContainsKey(f.Rechner))).OrderBy(f => f.Art).ThenBy(f => Ordnung(f.Rechner))];
    }

    internal static bool Privat(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 192 && b[1] == 168);
    }

    private static long Ordnung(string ip) => IPAddress.TryParse(ip, out var a) ? a.GetAddressBytes().Aggregate(0L, (s, b) => s * 256 + b) : long.MaxValue;

    public static async Task<IReadOnlyList<Fund>> YiAsync(IEnumerable<string> rechner, CancellationToken ct, bool geduldig = false)
    {
        var funde = new ConcurrentBag<Fund>();
        int frist = geduldig ? 5000 : 1500;   // über 1 s, damit auch ein wiederholtes Paket noch zählt
        await Parallel.ForEachAsync(rechner, new ParallelOptions { MaxDegreeOfParallelism = 64, CancellationToken = ct }, async (r, c) =>
        {
            var teile = r.Split(':');
            if (!await OffenAsync(teile[0], teile.Length > 1 ? int.Parse(teile[1]) : 80, frist, c)) return;
            try
            {
                var s = await YiHack.StatusAsync(r, new("", ""), c);
                if (YiHack.IstYiHack(s)) funde.Add(new(Art.yi, s.GetValueOrDefault("hostname") ?? "", r, r, false));
            }
            catch (AnmeldungNoetig)
            {
                // Könnte auch ein anderes Gerät sein. Erst mit Passwort lässt sich das prüfen, aber RTSP haben nur Kameras.
                if (await OffenAsync(teile[0], 554, frist, c)) funde.Add(new(Art.yi, "", r, r, true));
            }
            catch (Meldung) { }
        });
        return [.. funde];
    }

    public static async Task<bool> OffenAsync(string rechner, int port, int ms, CancellationToken ct)
    {
        using var t = new TcpClient();
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
        frist.CancelAfter(ms);
        try { await t.ConnectAsync(rechner, port, frist.Token); return true; }
        catch (Exception ex) when (ex is SocketException || (ex is OperationCanceledException && !ct.IsCancellationRequested)) { return false; }
    }

    private static async Task<IReadOnlyList<Fund>> OnvifAsync(IEnumerable<IPAddress> eigene, CancellationToken ct)
    {
        var funde = new ConcurrentDictionary<string, Fund>();
        await Task.WhenAll(eigene.Select(async a =>
        {
            try
            {
                using var u = new UdpClient(new IPEndPoint(a, 0));
                var frage = Encoding.UTF8.GetBytes($"""
                    <?xml version="1.0" encoding="UTF-8"?><s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope" xmlns:a="http://schemas.xmlsoap.org/ws/2004/08/addressing" xmlns:d="http://schemas.xmlsoap.org/ws/2005/04/discovery" xmlns:n="http://www.onvif.org/ver10/network/wsdl"><s:Header><a:Action>http://schemas.xmlsoap.org/ws/2005/04/discovery/Probe</a:Action><a:MessageID>uuid:{Guid.NewGuid()}</a:MessageID><a:To>urn:schemas-xmlsoap-org:ws:2005:04:discovery</a:To></s:Header><s:Body><d:Probe><d:Types>n:NetworkVideoTransmitter</d:Types></d:Probe></s:Body></s:Envelope>
                    """);
                var ziel = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 3702);
                using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
                frist.CancelAfter(4000);
                await u.SendAsync(frage, ziel, frist.Token);
                await Task.Delay(300, frist.Token);
                await u.SendAsync(frage, ziel, frist.Token);   // UDP geht gern einmal verloren
                while (true)
                {
                    var r = await u.ReceiveAsync(frist.Token);
                    if (Lesen(Encoding.UTF8.GetString(r.Buffer), r.RemoteEndPoint.Address.ToString()) is { } f) funde.TryAdd(f.Rechner, f);
                }
            }
            catch (Exception ex) when (ex is SocketException || (ex is OperationCanceledException && !ct.IsCancellationRequested)) { }
        }));
        return [.. funde.Values];
    }

    /// <summary>Nur Adressen auf dem Gerät, das geantwortet hat: Sonst könnte ein Gerät das Passwort woanders hinlenken.</summary>
    internal static Fund? Lesen(string xml, string absender)
    {
        try
        {
            var x = XDocument.Parse(xml);
            var adresse = x.Descendants().Where(e => e.Name.LocalName == "XAddrs").SelectMany(e => e.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .FirstOrDefault(a => Uri.TryCreate(a, UriKind.Absolute, out var u) && u.Scheme == "http" && u.Host == absender);
            if (adresse is null) return null;
            var name = x.Descendants().Where(e => e.Name.LocalName == "Scopes").SelectMany(e => e.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .FirstOrDefault(s => s.StartsWith("onvif://www.onvif.org/name/", StringComparison.OrdinalIgnoreCase));
            return new(Art.netz, name is null ? "Netzwerkkamera" : Uri.UnescapeDataString(name[27..]), absender, adresse, true);
        }
        catch (System.Xml.XmlException) { return null; }
    }
}

/// <summary>Fragt eine ONVIF-Kamera nach den Adressen ihrer Livebilder.</summary>
public static class Onvif
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(4) })
    { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 * 1024 };

    /// <summary>Großes und, falls vorhanden, kleines Livebild.</summary>
    public static async Task<(string Gross, string Klein)> AdressenAsync(string dienst, Zugang z, CancellationToken ct)
    {
        var geraet = new Uri(dienst);
        var abweichung = await AbweichungAsync(geraet, ct);
        var faehig = await FragenAsync(geraet, "<GetCapabilities xmlns=\"http://www.onvif.org/ver10/device/wsdl\"><Category>Media</Category></GetCapabilities>", z, abweichung, ct);
        var medien = faehig.Descendants().Where(e => e.Name.LocalName == "Media").Elements().FirstOrDefault(e => e.Name.LocalName == "XAddr")?.Value;
        var ziel = Uri.TryCreate(medien, UriKind.Absolute, out var m) ? new UriBuilder(geraet) { Port = m.Port, Path = m.AbsolutePath }.Uri : geraet;
        var profile = (await FragenAsync(ziel, "<GetProfiles xmlns=\"http://www.onvif.org/ver10/media/wsdl\"/>", z, abweichung, ct)).Descendants()
            .Where(e => e.Name.LocalName == "Profiles" && e.Attribute("token") is not null)
            .Select(e => (Token: e.Attribute("token")!.Value, Breite: e.Descendants().Where(b => b.Name.LocalName == "Width").Select(b => int.TryParse(b.Value, out var w) ? w : 0).DefaultIfEmpty().Max()))
            .OrderByDescending(p => p.Breite).ToList();
        if (profile.Count == 0) throw new Meldung("Die Kamera nennt kein Livebild.");
        var gross = await StromAsync(profile[0].Token);
        return (gross, profile.Count > 1 ? await StromAsync(profile[^1].Token) : "");

        async Task<string> StromAsync(string token)
        {
            var frage = new XElement(XName.Get("GetStreamUri", "http://www.onvif.org/ver10/media/wsdl"),
                XElement.Parse("<StreamSetup xmlns=\"http://www.onvif.org/ver10/media/wsdl\"><Stream xmlns=\"http://www.onvif.org/ver10/schema\">RTP-Unicast</Stream><Transport xmlns=\"http://www.onvif.org/ver10/schema\"><Protocol>RTSP</Protocol></Transport></StreamSetup>"),
                new XElement(XName.Get("ProfileToken", "http://www.onvif.org/ver10/media/wsdl"), token));
            var u = (await FragenAsync(ziel, frage.ToString(SaveOptions.DisableFormatting), z, abweichung, ct)).Descendants().FirstOrDefault(e => e.Name.LocalName == "Uri")?.Value;
            var adresse = Adressen.Livebild(u ?? "").Adresse;
            return new Uri(adresse).Host == geraet.Host ? adresse : throw new Meldung("Die Kamera nennt ein Livebild auf einem anderen Gerät.");
        }
    }

    // Die Anmeldung enthält die Uhrzeit, und viele Kameras gehen falsch.
    private static async Task<TimeSpan> AbweichungAsync(Uri dienst, CancellationToken ct)
    {
        try
        {
            var x = await FragenAsync(dienst, "<GetSystemDateAndTime xmlns=\"http://www.onvif.org/ver10/device/wsdl\"/>", new("", ""), default, ct);
            var utc = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "UTCDateTime");
            int Zahl(string n) => int.Parse(utc!.Descendants().First(e => e.Name.LocalName == n).Value);
            return utc is null ? default : new DateTime(Zahl("Year"), Zahl("Month"), Zahl("Day"), Zahl("Hour"), Zahl("Minute"), Math.Min(Zahl("Second"), 59), DateTimeKind.Utc) - DateTime.UtcNow;
        }
        catch (Exception ex) when (ex is AnmeldungNoetig or FormatException or ArgumentException or InvalidOperationException) { return default; }
    }

    private static async Task<XDocument> FragenAsync(Uri ziel, string inhalt, Zugang z, TimeSpan abweichung, CancellationToken ct)
    {
        var kopf = "";
        if (z.Benutzer.Length > 0)
        {
            var einmal = RandomNumberGenerator.GetBytes(16);
            var zeit = (DateTime.UtcNow + abweichung).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
            var probe = Convert.ToBase64String(SHA1.HashData([.. einmal, .. Encoding.UTF8.GetBytes(zeit + z.Passwort)]));
            kopf = $"""<s:Header><Security s:mustUnderstand="1" xmlns="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd"><UsernameToken><Username>{new XText(z.Benutzer)}</Username><Password Type="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-username-token-profile-1.0#PasswordDigest">{probe}</Password><Nonce EncodingType="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary">{Convert.ToBase64String(einmal)}</Nonce><Created xmlns="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd">{zeit}</Created></UsernameToken></Security></s:Header>""";
        }
        try
        {
            using var c = new StringContent($"""<?xml version="1.0" encoding="UTF-8"?><s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope">{kopf}<s:Body>{inhalt}</s:Body></s:Envelope>""", Encoding.UTF8, "application/soap+xml");
            using var r = await Http.PostAsync(ziel, c, ct);
            var text = await r.Content.ReadAsStringAsync(ct);
            if (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden || text.Contains("NotAuthorized") || text.Contains("FailedAuthentication"))
                throw new AnmeldungNoetig(z.Benutzer.Length > 0 ? "Benutzername oder Passwort stimmt nicht" : "Passwort nötig");
            if (!r.IsSuccessStatusCode) throw new Meldung($"Die Kamera antwortet mit Fehler {(int)r.StatusCode}.");
            return XDocument.Parse(text);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested)) { throw new Meldung("Die Kamera ist über ONVIF nicht erreichbar.", ex); }
        catch (System.Xml.XmlException ex) { throw new Meldung("Die Kamera gibt über ONVIF eine unverständliche Antwort.", ex); }
    }
}

public static class Adressen
{
    /// <summary>Prüft die Adresse eines Livebilds und trennt Zugangsdaten ab.</summary>
    public static (string Adresse, Zugang? Zugang) Livebild(string eingabe)
    {
        if (!Uri.TryCreate(eingabe.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("rtsp" or "rtsps" or "http" or "https") || u.Host.Length == 0)
            throw new Meldung("Diese Adresse ist kein Livebild. Sie beginnt meist mit rtsp:// und steht in der Anleitung der Kamera.");
        // Hinter „#“ stünden Optionen für go2rtc, die gehören nicht zur Kamera.
        var ohne = u.GetComponents(UriComponents.SchemeAndServer | UriComponents.PathAndQuery, UriFormat.UriEscaped).Replace("\\", "%5C").Replace("\"", "%22").Replace("$", "%24");
        if (u.UserInfo.Length == 0) return (ohne, null);
        var teile = u.UserInfo.Split(':', 2);
        return (ohne, new(Uri.UnescapeDataString(teile[0]), teile.Length > 1 ? Uri.UnescapeDataString(teile[1]) : ""));
    }

    /// <summary>Rechnername oder IP-Adresse, auch aus http://… herausgelöst.</summary>
    public static string Rechner(string eingabe)
    {
        var t = eingabe.Trim();
        if (!t.Contains("://")) t = "http://" + t;
        return Uri.TryCreate(t, UriKind.Absolute, out var u) && u.Scheme == "http" && u.Host.Length > 0 && u.UserInfo.Length == 0 ? u.Authority
            : throw new Meldung("Diese Adresse ist ungültig. Sie sieht zum Beispiel so aus: 192.168.178.60");
    }

    /// <summary>Enthält das Passwort und darf nur im Arbeitsspeicher stehen. Passt unverändert in YAML-Anführungszeichen.</summary>
    public static string MitZugang(string adresse, Zugang z)
    {
        if (z.Benutzer.Length == 0) return adresse;
        int i = adresse.IndexOf("://", StringComparison.Ordinal) + 3;
        return adresse[..i] + Uri.EscapeDataString(z.Benutzer) + ":" + Uri.EscapeDataString(z.Passwort) + "@" + adresse[i..];
    }
}
