using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Core.Docking;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;

namespace Lekuk.App.Docking;

/// <summary>Ikon aplikasi: pilihan pengguna, lalu paket ikon, lalu ikon asli dari Windows.</summary>
public static class DockIcons
{
    public static readonly string[] Types = [".svg", ".png", ".ico", ".webp", ".jpg"];
    private static (string Folder, DateTime At, Dictionary<string, string> Files) _pack = ("", default, []);

    /// <param name="pixels">Ukuran terbesar yang akan tampil, supaya tetap tajam saat dibesarkan.</param>
    /// <param name="fresh">Ikonnya bisa berubah, seperti Tempat Sampah kosong dan terisi.</param>
    public static async Task<ImageSource?> GetAsync(string target, string name, string custom, string packFolder, int pixels, bool fresh = false)
    {
        string? file = custom.Length > 0 && File.Exists(custom) ? custom : packFolder.Length > 0 ? await Task.Run(() => InPack(packFolder, name, target)) : null;
        if (file is not null && await ReadAsync(file, pixels) is { } chosen) return chosen;
        if (fresh) IconLoader.Forget(target);
        return await IconLoader.GetAsync(target, pixels, true) is BitmapSource image ? await Painter.Run(() => Fit(image)) : null;
    }

    public static async Task<ImageSource?> ReadAsync(string file, int pixels)
    {
        try
        {
            bool vector = Path.GetExtension(file).Equals(".svg", StringComparison.OrdinalIgnoreCase);
            return await Painter.Run(() => vector ? Svg(File.ReadAllText(file), pixels) : Images.Decode(File.ReadAllBytes(file), pixels));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException or InvalidOperationException or ArgumentException or NotSupportedException or FormatException) { return null; }
    }

    // Digambar sekali menjadi piksel: gambar vektor yang rumit akan berat bila digambar ulang tiap kali ikonnya membesar.
    private static BitmapSource? Svg(string text, int pixels)
    {
        var settings = new WpfDrawingSettings { IncludeRuntime = false, TextAsGeometry = true };
        using var reader = new StringReader(SvgText.Clean(text));
        using var svg = new FileSvgReader(settings);
        if (svg.Read(reader) is not { } drawing || drawing.Bounds is not { IsEmpty: false, Width: > 0, Height: > 0 } bounds) return null;
        double scale = pixels / Math.Max(bounds.Width, bounds.Height);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, (pixels - bounds.Width * scale) / 2 - bounds.X * scale, (pixels - bounds.Height * scale) / 2 - bounds.Y * scale));
            dc.DrawDrawing(drawing);
        }
        var image = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        image.Freeze();
        return image;
    }

    // Nama berkas paket ikon beragam: "chrome", "Google Chrome", atau "google-chrome".
    private static string? InPack(string folder, string name, string target)
    {
        var pack = _pack;
        if (pack.Folder != folder || DateTime.Now - pack.At > TimeSpan.FromMinutes(1))
        {
            var files = new Dictionary<string, string>();
            try
            {
                foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true }).Take(20_000))
                    if (Types.Contains(Path.GetExtension(file).ToLowerInvariant())) files.TryAdd(Plain(Path.GetFileNameWithoutExtension(file)), file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _pack = pack = (folder, DateTime.Now, files);
        }
        string id = target.StartsWith(AppMatch.Folder, StringComparison.OrdinalIgnoreCase) ? target[AppMatch.Folder.Length..] : target;
        foreach (string guess in new[] { name, Path.GetFileNameWithoutExtension(id.Replace('/', '\\')), id.Split('_', '!')[0].Split('.')[^1] })
            if (Plain(guess) is { Length: > 0 } key && pack.Files.TryGetValue(key, out string? found)) return found;
        return null;
    }

    private static string Plain(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    // Sebagian ikon Windows punya pinggiran kosong lebar, sehingga tampak lebih kecil daripada tetangganya.
    private static ImageSource Fit(BitmapSource image)
    {
        int width = image.PixelWidth, height = image.PixelHeight, left = width, top = height, right = -1, bottom = -1;
        var pixels = Images.Pixels(image);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (pixels[(y * width + x) * 4 + 3] < 24) continue;
                (left, right) = (Math.Min(left, x), Math.Max(right, x));
                (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
            }
        if (right < 0) return image;
        int content = Math.Max(right - left, bottom - top) + 1, side = Math.Min(Math.Min(width, height), (int)Math.Ceiling(content * 1.04));
        if (side >= Math.Min(width, height) * 0.95) return image;
        int cx = Math.Clamp((left + right + 1 - side) / 2, 0, width - side), cy = Math.Clamp((top + bottom + 1 - side) / 2, 0, height - side);
        var fitted = new CroppedBitmap(image, new Int32Rect(cx, cy, side, side));
        fitted.Freeze();
        return fitted;
    }
}
