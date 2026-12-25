using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>Latar notch: polos, atau kaca dari wallpaper yang diburamkan. Dipakai notch, pratinjau, dan pengenalan supaya ketiganya sama.</summary>
public sealed class NotchBack(AppServices app, NotchShape shape)
{
    private const int Tall = 430, Wide = 820;
    private (string Key, ImageSource? Image) _made = ("", null);
    private string _asked = "";

    /// <summary>Kepekatan warna di atas kacanya yang akhirnya dipakai, 0 sampai 1.</summary>
    public double Tint { get; private set; } = 1;
    /// <summary>Kacanya baru selesai dihitung.</summary>
    public event Action? Ready;

    /// <param name="scale">Skala notch di jendelanya.</param>
    /// <param name="offset">Geseran notch dari tengah layar, dalam satuan tampilan.</param>
    public void Apply(MonitorBounds monitor, double scale, double offset = 0)
    {
        var s = app.Settings.Current;
        bool floating = s.Style == NotchStyle.Floating;
        if (s.Backdrop == NotchBackdrop.Plain)
        {
            Tint = s.OpacityPercent / 100.0;
            shape.Behind(null, default);
            shape.Configure(floating, Theme.Surface, Theme.Grain);
            return;
        }
        string key = $"{monitor}|{s.GlassBlur}|{Docking.Glass.Sample?.GetHashCode()}";
        if (key != _made.Key && key != _asked) _ = LoadAsync(key, monitor, scale, offset);
        double dpi = DisplayInfo.ScaleOf(monitor), width = monitor.Width / dpi / scale, height = monitor.Height / dpi / scale, top = floating ? s.TopMargin : 0;
        // Selama gambarnya belum ada, latarnya tetap pekat supaya teksnya terbaca.
        Tint = _made.Image is null ? 0.94 : Needed(_made.Image as BitmapSource, s.GlassTint / 100.0, Wide / width, (Tall + top) / height);
        shape.Behind(_made.Image, new Rect(-width / 2 - offset / scale, -top, width, height));
        shape.Configure(floating, Theme.SurfaceAt(Tint), Theme.Grain);
    }

    /// <summary>Wallpaper berganti, jadi kacanya dihitung lagi.</summary>
    public void Forget() => (_made, _asked) = ((" ", _made.Image), "");

    private async Task LoadAsync(string key, MonitorBounds monitor, double scale, double offset)
    {
        _asked = key;
        var image = await app.Glass.GetAsync(monitor, app.Settings.Current.GlassBlur);
        if (_asked != key) return;
        (_made, _asked) = ((key, image), "");
        _measured = default;
        Apply(monitor, scale, offset);
        Ready?.Invoke();
    }

    private (ImageSource? Image, double Wide, double Tall, Rgb Tone, Rgb Worst) _measured;

    /// <summary>Kepekatan pilihan pengguna, atau lebih bila wallpaper di belakangnya membuat teks sulit dibaca.</summary>
    private double Needed(BitmapSource? image, double wanted, double wide, double tall)
    {
        if (image is null) return wanted;
        var tone = Theme.Tone;
        if (_measured.Image != image || (_measured.Wide, _measured.Tall, _measured.Tone) != (wide, tall, tone.Text)) _measured = (image, wide, tall, tone.Text, Worst(image, wide, tall, tone.Text));
        for (double tint = wanted; tint < 1; tint += 0.02)
            if (Reads(tone.Top, tint) && Reads(tone.Bottom, tint)) return tint;
        return 1;

        bool Reads(Rgb surface, double tint) => _measured.Worst.Mix(surface, tint).Contrast(tone.TextDim) >= 4.5;
    }

    /// <summary>Warna di belakang notch yang paling dekat dengan warna teksnya.</summary>
    private static Rgb Worst(BitmapSource image, double wide, double tall, Rgb text)
    {
        var pixels = Images.Pixels(image);
        int width = image.PixelWidth, left = Math.Max(0, (int)(width * (0.5 - wide / 2))), right = Math.Min(width - 1, (int)(width * (0.5 + wide / 2))), bottom = Math.Min(image.PixelHeight - 1, (int)(image.PixelHeight * tall));
        var worst = new Rgb((byte)(255 - text.R), (byte)(255 - text.G), (byte)(255 - text.B));
        double least = double.MaxValue;
        for (int y = 0; y <= bottom; y += 3)
            for (int x = left; x <= right; x += 3)
            {
                int at = (y * width + x) * 4;
                var color = new Rgb(pixels[at + 2], pixels[at + 1], pixels[at]);
                double contrast = color.Contrast(text);
                if (contrast < least) (least, worst) = (contrast, color);
            }
        return worst;
    }
}
