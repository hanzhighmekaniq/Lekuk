using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lekuk.App.Ui;

public static class Images
{
    /// <summary>Gambar tegak sesuai arah kamera, tidak lebih besar dari aslinya. Null bila data bukan gambar yang dikenali.</summary>
    /// <param name="width">Lebar yang dibutuhkan, dalam piksel.</param>
    public static BitmapSource? Decode(byte[]? bytes, int width)
    {
        if (bytes is null || bytes.Length == 0) return null;
        using var stream = new MemoryStream(bytes, writable: false);
        return Decode(stream, width);
    }

    // BitmapCacheOption.OnLoad melepaskan berkas setelah dekode. Tidak perlu menyalin seluruh foto ke byte[].
    public static BitmapSource? DecodeFile(string path, int width)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Decode(stream, width);
    }

    private static BitmapSource? Decode(Stream source, int width)
    {
        try
        {
            var frame = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            var rotation = Turn(frame);
            bool sideways = rotation is Rotation.Rotate90 or Rotation.Rotate270;
            int full = sideways ? frame.PixelHeight : frame.PixelWidth;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            // Ukuran dekode berlaku sebelum gambarnya diputar.
            if (width < full) { if (sideways) image.DecodePixelHeight = width; else image.DecodePixelWidth = width; }
            image.Rotation = rotation;
            source.Position = 0;
            image.StreamSource = source;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException or OverflowException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>Ukuran gambar setelah ditegakkan.</summary>
    public static (int Width, int Height)? Measure(byte[] bytes)
    {
        try
        {
            var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            return Turn(frame) is Rotation.Rotate90 or Rotation.Rotate270 ? (frame.PixelHeight, frame.PixelWidth) : (frame.PixelWidth, frame.PixelHeight);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>Memotong bagian tengah supaya gambar memenuhi ukuran ini, lalu mengambil pikselnya.</summary>
    public static byte[] Fill(BitmapSource image, int width, int height)
    {
        double scale = Math.Max(width / (double)image.PixelWidth, height / (double)image.PixelHeight);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            double w = image.PixelWidth * scale, h = image.PixelHeight * scale;
            dc.DrawImage(image, new Rect((width - w) / 2, (height - h) / 2, w, h));
        }
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return Pixels(target);
    }

    /// <summary>Gambar utuh di tengah; sisa tempatnya diisi salinan buramnya sendiri.</summary>
    public static byte[] Whole(BitmapSource image, int width, int height)
    {
        // Dibuat kecil lalu diperbesar: lebih cepat, dan hasil akhirnya sama halusnya.
        const int small = 320;
        int low = Math.Max(1, small * height / width);
        var pixels = Fill(image, small, low);
        Core.Desk.Blur.Soften(pixels, small, low, 14);
        double scale = Math.Min(width / (double)image.PixelWidth, height / (double)image.PixelHeight), w = image.PixelWidth * scale, h = image.PixelHeight * scale;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(FromPixels(pixels, small, low), new Rect(0, 0, width, height));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x48, 0, 0, 0)), null, new Rect(0, 0, width, height));
            dc.DrawImage(image, new Rect((width - w) / 2, (height - h) / 2, w, h));
        }
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return Pixels(target);
    }

    public static byte[] Pixels(BitmapSource image)
    {
        if (image.Format != PixelFormats.Pbgra32) image = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        return pixels;
    }

    public static BitmapSource FromPixels(byte[] pixels, int width, int height)
    {
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }

    private static Rotation Turn(BitmapFrame frame)
    {
        try
        {
            // JPEG dan HEIC menyimpan arah kamera di tempat yang berbeda.
            foreach (string query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" })
                if (frame.Metadata is BitmapMetadata data && data.ContainsQuery(query) && data.GetQuery(query) is ushort turn)
                    return turn switch { 3 or 4 => Rotation.Rotate180, 5 or 6 => Rotation.Rotate90, 7 or 8 => Rotation.Rotate270, _ => Rotation.Rotate0 };
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException or IOException or System.Runtime.InteropServices.COMException) { }
        return Rotation.Rotate0;
    }
}
