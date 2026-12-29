using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using AshtaPrint.Kern;

namespace AshtaPrint;

internal static class Foto
{
    private const int MaxKante = 2048;
    private const int ExifDrehung = 0x0112;

    /// <summary>
    /// Zeichnet das Bild neu als JPEG: richtig gedreht, verkleinert und ohne Metadaten.
    /// Handyfotos enthalten oft den Aufnahmeort, der damit nicht an die KI geht.
    /// </summary>
    public static byte[] Aufbereiten(Image original)
    {
        using var kopie = new Bitmap(original);
        if (original.PropertyIdList.Contains(ExifDrehung) && original.GetPropertyItem(ExifDrehung)?.Value is { Length: >= 2 } w)
            kopie.RotateFlip(BitConverter.ToUInt16(w, 0) switch
            {
                2 => RotateFlipType.RotateNoneFlipX,
                3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX,
                5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone,
                7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone,
            });

        double faktor = Math.Min(1.0, (double)MaxKante / Math.Max(kopie.Width, kopie.Height));
        using var ziel = new Bitmap(Math.Max(1, (int)(kopie.Width * faktor)), Math.Max(1, (int)(kopie.Height * faktor)), PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(ziel))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(kopie, 0, 0, ziel.Width, ziel.Height);
        }
        using var s = new MemoryStream();
        using var p = new EncoderParameters(1);
        p.Param[0] = new EncoderParameter(Encoder.Quality, 88L);
        ziel.Save(s, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), p);
        return s.ToArray();
    }

    /// <summary>Kamerabild so gedreht, wie OctoPrint es anzeigt: erst spiegeln, dann 90° gegen den Uhrzeigersinn.</summary>
    private static Bitmap WieOctoPrint(byte[] roh, Kamera k)
    {
        using var s = new MemoryStream(roh);
        using var bild = Image.FromStream(s);
        var kopie = new Bitmap(bild);
        if (k.SpiegelnH) kopie.RotateFlip(RotateFlipType.RotateNoneFlipX);
        if (k.SpiegelnV) kopie.RotateFlip(RotateFlipType.RotateNoneFlipY);
        if (k.Drehen90) kopie.RotateFlip(RotateFlipType.Rotate270FlipNone);
        return kopie;
    }

    /// <summary>Ganzes Bild einer Kamera, so gedreht wie eingestellt, aber noch ohne Zuschnitt und verdeckte Bereiche.</summary>
    /// <param name="passwort">Klartext, nur für eine weitere Kamera.</param>
    public static async Task<Bitmap> KameraRohAsync(KameraEinstellung e, string passwort, OctoPrintClient? pi, CancellationToken ct)
    {
        Bitmap bild;
        if (e.IstOctoPrint)
        {
            if (pi is null) throw new InvalidOperationException("Für die OctoPrint-Kamera erst im Tab „Assistent“ mit OctoPrint verbinden.");
            var (roh, k) = await pi.KamerabildAsync(ct);
            bild = WieOctoPrint(roh, k);
        }
        else
        {
            using var s = new MemoryStream(await Kameraabruf.HolenAsync(Kameraabruf.Lesen(e.Adresse).Adresse, e.Benutzer, passwort, ct));
            using var b = Image.FromStream(s);
            bild = new Bitmap(b);
        }
        bild.RotateFlip((RotateFlipType)(e.Drehung & 3));   // 0 bis 3 sind Vierteldrehungen im Uhrzeigersinn
        return bild;
    }

    /// <summary>Fertiges Kamerabild. Was verdeckt oder abgeschnitten ist, steht nicht mehr darin.</summary>
    public static async Task<byte[]> VonKameraAsync(KameraEinstellung e, OctoPrintClient? pi, CancellationToken ct)
    {
        var passwort = Einstellungen.PasswortOeffnen(e.PasswortGeschuetzt)
            ?? throw new InvalidOperationException("Das Passwort der Kamera lässt sich nicht lesen. Trag es unter „Kameras …“ neu ein.");
        using var bild = await KameraRohAsync(e, passwort, pi, ct);
        return Zugeschnitten(bild, e);
    }

    public static byte[] Zugeschnitten(Bitmap bild, KameraEinstellung e)
    {
        using (var g = Graphics.FromImage(bild))
            foreach (var v in e.Verdeckt)
            {
                var (x, y, b, h) = v.Punkte(bild.Width, bild.Height);
                g.FillRectangle(Brushes.Black, x, y, b, h);
            }
        if (e.Zuschnitt is not { } z) return Aufbereiten(bild);
        var p = z.Punkte(bild.Width, bild.Height);
        using var teil = bild.Clone(new Rectangle(p.X, p.Y, p.Breite, p.Hoehe), PixelFormat.Format24bppRgb);
        return Aufbereiten(teil);
    }

    public static byte[] Laden(string pfad) => Laden(File.ReadAllBytes(pfad));

    public static byte[] Laden(byte[] datei)
    {
        using var s = new MemoryStream(datei);
        using var bild = Image.FromStream(s);
        return Aufbereiten(bild);
    }
}
