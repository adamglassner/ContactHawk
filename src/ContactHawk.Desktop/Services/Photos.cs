using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ContactHawk.Services;

/// <summary>Contact photos: any picture becomes a 256×256 JPEG (cropped to a square from the middle), kept in the
/// address book as base64.</summary>
public static class Photos
{
    public const int Size = 256;
    private static readonly Dictionary<string, ImageSource> Cache = [];

    public static string FromFile(string path) => FromBytes(File.ReadAllBytes(path));

    public static string FromBytes(byte[] bytes)
    {
        var src = new BitmapImage();
        using (var ms = new MemoryStream(bytes))
        {
            src.BeginInit();
            src.CacheOption = BitmapCacheOption.OnLoad;
            src.StreamSource = ms;
            src.EndInit();
        }
        int side = Math.Min(src.PixelWidth, src.PixelHeight);
        BitmapSource square = new CroppedBitmap(src, new System.Windows.Int32Rect((src.PixelWidth - side) / 2, (src.PixelHeight - side) / 2, side, side));
        double scale = (double)Size / side;
        BitmapSource scaled = new TransformedBitmap(square, new ScaleTransform(scale, scale));
        var enc = new JpegBitmapEncoder { QualityLevel = 85 };
        enc.Frames.Add(BitmapFrame.Create(scaled));
        using var outMs = new MemoryStream();
        enc.Save(outMs);
        return Convert.ToBase64String(outMs.ToArray());
    }

    /// <summary>The photo as an image, or null if it can't be read.</summary>
    public static ImageSource? Image(string? base64)
    {
        if (string.IsNullOrEmpty(base64)) return null;
        if (Cache.TryGetValue(base64, out var cached)) return cached;
        try
        {
            var img = new BitmapImage();
            using (var ms = new MemoryStream(Convert.FromBase64String(base64)))
            {
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = ms;
                img.EndInit();
            }
            img.Freeze();
            if (Cache.Count > 500) Cache.Clear();
            Cache[base64] = img;
            return img;
        }
        catch
        {
            return null;
        }
    }
}
