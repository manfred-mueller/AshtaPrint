using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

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

    public static byte[] Laden(string pfad) => Laden(File.ReadAllBytes(pfad));

    public static byte[] Laden(byte[] datei)
    {
        using var s = new MemoryStream(datei);
        using var bild = Image.FromStream(s);
        return Aufbereiten(bild);
    }
}
