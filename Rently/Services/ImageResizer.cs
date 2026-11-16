using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Versioning;

namespace Rently.Services;

/// <summary>
/// Makes smaller JPEG copies of public photos for cards, thumbnails and the item gallery, so pages don't download
/// full-size uploads. Windows only (GDI+); on other platforms callers fall back to the original file.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ImageResizer
{
    private const int ExifOrientation = 0x0112;

    /// <summary>Writes a JPEG no wider than <paramref name="maxWidth"/> to <paramref name="dest"/>. Returns false if the source can't be read.</summary>
    public static bool TryResize(string src, string dest, int maxWidth)
    {
        try
        {
            using var img = Image.FromFile(src);
            ApplyExifOrientation(img);
            var width = Math.Min(maxWidth, img.Width);
            var height = Math.Max(1, (int)Math.Round(img.Height * (double)width / img.Width));
            using var bmp = new Bitmap(width, height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White); // transparent PNG areas become white in the JPEG
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using var attrs = new ImageAttributes();
                attrs.SetWrapMode(WrapMode.TileFlipXY); // no dark seam on the edges
                g.DrawImage(img, new Rectangle(0, 0, width, height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attrs);
            }
            var jpeg = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
            using var ps = new EncoderParameters(1);
            ps.Param[0] = new EncoderParameter(Encoder.Quality, 80L);
            var tmp = dest + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            bmp.Save(tmp, jpeg, ps);
            File.Move(tmp, dest, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Phone photos are often stored sideways with an EXIF orientation flag; the resized copy has no EXIF, so rotate the pixels.
    private static void ApplyExifOrientation(Image img)
    {
        if (!img.PropertyIdList.Contains(ExifOrientation)) return;
        var value = img.GetPropertyItem(ExifOrientation)?.Value;
        if (value is null || value.Length == 0) return;
        var flip = value[0] switch
        {
            2 => RotateFlipType.RotateNoneFlipX,
            3 => RotateFlipType.Rotate180FlipNone,
            4 => RotateFlipType.Rotate180FlipX,
            5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone,
            7 => RotateFlipType.Rotate270FlipX,
            8 => RotateFlipType.Rotate270FlipNone,
            _ => RotateFlipType.RotateNoneFlipNone
        };
        if (flip != RotateFlipType.RotateNoneFlipNone) img.RotateFlip(flip);
    }
}
