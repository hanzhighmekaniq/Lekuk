using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>Warna bersama untuk semua jendela Lekuk. Dipakai lewat DynamicResource.</summary>
public static class Theme
{
    public static readonly Brush Red = Solid(0xFF, 0x45, 0x3A), DeepRed = Solid(0xC4, 0x27, 0x1D), Orange = Solid(0xFF, 0x9F, 0x0A), Green = Solid(0x34, 0xC7, 0x59),
        Blue = Solid(0x0A, 0x84, 0xFF), Gray = Solid(0x8E, 0x8E, 0x93);

    public static bool IsLight { get; private set; }
    public static Brush Accent { get; private set; } = Brushes.White;
    public static Brush Track { get; private set; } = Brushes.Gray;
    public static Brush Surface { get; private set; } = Brushes.Black;
    public static SurfaceTone Tone { get; private set; } = SurfaceTone.From(new(), false);
    /// <summary>Butiran halus di atas latar notch; null bila dimatikan.</summary>
    public static Brush? Grain { get; private set; }

    private static (bool Light, NotchTheme Theme, string Accent, int Opacity, string Top, string Bottom, SurfaceFill Fill, int Grain)? _applied;

    public static void Apply(AppSettings s)
    {
        bool light = s.Theme == NotchTheme.Light || (s.Theme == NotchTheme.Windows && WindowsTheme.AppsUseLight());
        var key = (light, s.Theme, s.Accent, s.OpacityPercent, s.SurfaceColor, s.SurfaceColor2, s.SurfaceFill, s.SurfaceGrain);
        if (_applied == key) return;
        var tone = SurfaceTone.From(s, light);
        (Tone, IsLight) = (tone, tone.IsLight);
        Fill(Application.Current.Resources, s, tone);
        Grain = MakeGrain(s.SurfaceGrain);
        _applied = key;
    }

    public static bool IsLightFor(PartTheme theme) => theme switch { PartTheme.Dark => false, PartTheme.Light => true, _ => IsLight };

    /// <summary>Tema tersendiri untuk satu jendela, misalnya Dock gelap saat notch terang.</summary>
    public static void Fill(ResourceDictionary r, AppSettings s, PartTheme theme)
    {
        if (theme != PartTheme.Same) { Fill(r, s, SurfaceTone.From(new() { Accent = s.Accent }, IsLightFor(theme))); return; }
        foreach (string key in Keys) r.Remove(key);
    }

    /// <summary>Panel yang dibuka dari jendela itu memakai tema yang sama.</summary>
    public static void Inherit(ResourceDictionary from, ResourceDictionary to)
    {
        foreach (string key in Keys) if (from.Contains(key)) to[key] = from[key];
    }

    private static readonly string[] Keys = ["Fg", "FgDim", "FgFaint", "Hover", "Soft", "Faint", "Clear", "Track", "Accent", "AccentText", "OnAccent", "Surface", "Panel"];

    private static void Fill(ResourceDictionary r, AppSettings s, SurfaceTone tone)
    {
        bool light = tone.IsLight;
        byte alpha = (byte)Math.Round(255 * s.OpacityPercent / 100.0);
        var accent = Frozen((Color)ColorConverter.ConvertFromString(s.Accent));
        var track = light ? Alpha(0x22, 0x00) : Alpha(0x2C, 0xFF);
        var surface = SurfaceOf(tone, alpha);
        if (ReferenceEquals(r, Application.Current.Resources)) (Accent, Track, Surface) = (accent, track, surface);

        r["Fg"] = Frozen(ToColor(tone.Text));
        r["FgDim"] = Frozen(ToColor(tone.TextDim));
        r["FgFaint"] = Frozen(ToColor(tone.TextFaint));
        r["Hover"] = light ? Alpha(0x12, 0x00) : Alpha(0x1C, 0xFF);
        r["Soft"] = light ? Alpha(0x12, 0x00) : Alpha(0x1E, 0xFF);
        r["Faint"] = light ? Alpha(0x08, 0x00) : Alpha(0x0C, 0xFF);
        r["Clear"] = Brushes.Transparent;
        r["Track"] = track;
        r["Accent"] = accent;
        r["AccentText"] = Frozen(ToColor(tone.AccentText));
        // Semua pilihan aksen cukup terang, jadi teks gelap paling terbaca di atasnya.
        r["OnAccent"] = Solid(0x0B, 0x0B, 0x0D);
        r["Surface"] = surface;
        r["Panel"] = Frozen(ToColor(tone.Panel));
    }

    /// <summary>Warna latar notch dengan kepekatan sendiri, untuk di atas kaca.</summary>
    /// <param name="tint">0 sampai 1.</param>
    public static Brush SurfaceAt(double tint) => SurfaceOf(Tone, (byte)Math.Round(255 * tint));

    private static Brush SurfaceOf(SurfaceTone tone, byte alpha)
    {
        if (tone.Top == tone.Bottom) return Frozen(ToColor(tone.Top, alpha));
        var brush = new LinearGradientBrush(ToColor(tone.Top, alpha), ToColor(tone.Bottom, alpha), new Point(0.35, 0), new Point(0.65, 1));
        brush.Freeze();
        return brush;
    }

    private static Color ToColor(Rgb c, byte alpha = 255) => Color.FromArgb(alpha, c.R, c.G, c.B);

    private static ImageBrush? _grain;
    private static int _grainOf = -1;

    private static Brush? MakeGrain(int percent)
    {
        if (percent == 0) return null;
        if (_grain is not null && _grainOf == percent) return _grain;
        const int size = 160;
        var (pixels, random) = (new byte[size * size * 4], new Random(11));
        for (int i = 0; i < pixels.Length; i += 4)
        {
            // Bintik terang dan gelap sama banyak, jadi warna latarnya tidak bergeser.
            byte alpha = (byte)(random.NextDouble() * random.NextDouble() * 1.3 * percent), shade = random.Next(2) == 0 ? alpha : (byte)0;
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (shade, shade, shade, alpha);
        }
        var image = System.Windows.Media.Imaging.BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        image.Freeze();
        var brush = new ImageBrush(image) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, size * 0.8, size * 0.8), Stretch = Stretch.Fill };
        brush.Freeze();
        (_grain, _grainOf) = (brush, percent);
        return brush;
    }

    private static Brush Alpha(byte alpha, byte gray) => Frozen(Color.FromArgb(alpha, gray, gray, gray));
    private static Brush Solid(byte r, byte g, byte b) => Frozen(Color.FromRgb(r, g, b));

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>Teks yang bisa diterjemahkan di XAML: {ui:T 'Beranda'}.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string text) : MarkupExtension
{
    [ConstructorArgument("text")] public string Text { get; set; } = text;
    public override object ProvideValue(IServiceProvider services) => T(Text);
}
