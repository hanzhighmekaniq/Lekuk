using System.IO;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Core.Shelf;

namespace Lekuk.App;

/// <summary>Gambar yang disalin, dipadatkan untuk riwayat.</summary>
public static class ClipPicture
{
    /// <summary>Lebih besar dari ini tidak dicatat, misalnya foto panorama puluhan megapiksel.</summary>
    private const long MostPixels = 40_000_000;
    private const int SmallWidth = 160;

    /// <summary>Pikselnya diambil sekarang selagi clipboard belum berganti; sisanya dikerjakan di latar belakang.</summary>
    public static async Task<ClipImage?> MakeAsync(BitmapSource image)
    {
        int width = image.PixelWidth, height = image.PixelHeight;
        if (width <= 0 || height <= 0 || (long)width * height > MostPixels) return null;
        // Banyak aplikasi mengisi saluran transparannya dengan nol, sehingga gambarnya tampak kosong; di sini selalu dianggap penuh.
        var pixels = new byte[width * height * 4];
        new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0).CopyPixels(pixels, width * 4, 0);
        return await Painter.Run(() =>
        {
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            string hash = $"{width}x{height}:" + Convert.ToHexString(SHA256.HashData(pixels));
            var full = Images.FromPixels(pixels, width, height);
            byte[] png = Encode(full);
            double scale = Math.Min(1, SmallWidth / (double)width);
            return new ClipImage(png, scale < 1 ? Encode(new TransformedBitmap(full, new ScaleTransform(scale, Math.Max(scale, 1.0 / height)))) : png, width, height, hash);
        });
    }

    private static byte[] Encode(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
