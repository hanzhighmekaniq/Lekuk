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

    public static void Apply(AppSettings s)
    {
        IsLight = s.Theme == NotchTheme.Light || (s.Theme == NotchTheme.Windows && WindowsTheme.AppsUseLight());
        Fill(Application.Current.Resources, s, IsLight);
    }

    public static bool IsLightFor(PartTheme theme) => theme switch { PartTheme.Dark => false, PartTheme.Light => true, _ => IsLight };

    /// <summary>Tema tersendiri untuk satu jendela, misalnya Dock gelap saat notch terang.</summary>
    public static void Fill(ResourceDictionary r, AppSettings s, PartTheme theme)
    {
        if (theme != PartTheme.Same) { Fill(r, s, IsLightFor(theme)); return; }
        foreach (string key in Keys) r.Remove(key);
    }

    /// <summary>Panel yang dibuka dari jendela itu memakai tema yang sama.</summary>
    public static void Inherit(ResourceDictionary from, ResourceDictionary to)
    {
        foreach (string key in Keys) if (from.Contains(key)) to[key] = from[key];
    }

    private static readonly string[] Keys = ["Fg", "FgDim", "FgFaint", "Hover", "Soft", "Faint", "Clear", "Track", "Accent", "AccentText", "OnAccent", "Surface", "Panel"];

    private static void Fill(ResourceDictionary r, AppSettings s, bool light)
    {
        byte alpha = (byte)Math.Round(255 * s.OpacityPercent / 100.0);
        var accent = Frozen((Color)ColorConverter.ConvertFromString(s.Accent));
        var track = light ? Alpha(0x22, 0x00) : Alpha(0x2C, 0xFF);
        var surface = Frozen(light ? Color.FromArgb(alpha, 0xF7, 0xF7, 0xF9) : Color.FromArgb(alpha, 0x08, 0x08, 0x0A));
        if (ReferenceEquals(r, Application.Current.Resources)) (Accent, Track, Surface) = (accent, track, surface);

        r["Fg"] = light ? Solid(0x1C, 0x1C, 0x1E) : Solid(0xF5, 0xF5, 0xF7);
        r["FgDim"] = light ? Solid(0x5C, 0x5C, 0x63) : Solid(0xB4, 0xB4, 0xBC);
        r["FgFaint"] = light ? Solid(0x6E, 0x6E, 0x76) : Solid(0x8E, 0x8E, 0x96);
        r["Hover"] = light ? Alpha(0x12, 0x00) : Alpha(0x1C, 0xFF);
        r["Soft"] = light ? Alpha(0x12, 0x00) : Alpha(0x1E, 0xFF);
        r["Faint"] = light ? Alpha(0x08, 0x00) : Alpha(0x0C, 0xFF);
        r["Clear"] = Brushes.Transparent;
        r["Track"] = track;
        r["Accent"] = accent;
        r["AccentText"] = Frozen(Readable((Color)ColorConverter.ConvertFromString(s.Accent), light));
        // Semua pilihan aksen cukup terang, jadi teks gelap paling terbaca di atasnya.
        r["OnAccent"] = Solid(0x0B, 0x0B, 0x0D);
        r["Surface"] = surface;
        r["Panel"] = light ? Solid(0xF7, 0xF7, 0xF9) : Solid(0x1A, 0x1A, 0x1D);
    }

    /// <summary>Warna aksen untuk teks: di tema terang digelapkan sampai kontrasnya minimal 4,5 : 1.</summary>
    private static Color Readable(Color color, bool light)
    {
        if (!light) return color;
        for (double k = 1; k > 0.2; k -= 0.04)
        {
            var dark = Color.FromRgb((byte)(color.R * k), (byte)(color.G * k), (byte)(color.B * k));
            if (1.0 / (Luminance(dark) + 0.05) >= 4.8) return dark; // putih kebiruan panel sedikit lebih gelap dari putih
        }
        return color;

        static double Luminance(Color c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        static double Linear(byte v) => v / 255.0 is var x && x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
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
