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
        byte alpha = (byte)Math.Round(255 * s.OpacityPercent / 100.0);
        Accent = Frozen((Color)ColorConverter.ConvertFromString(s.Accent));
        Track = IsLight ? Alpha(0x22, 0x00) : Alpha(0x2C, 0xFF);
        Surface = Frozen(IsLight ? Color.FromArgb(alpha, 0xF7, 0xF7, 0xF9) : Color.FromArgb(alpha, 0x08, 0x08, 0x0A));

        var r = Application.Current.Resources;
        r["Fg"] = IsLight ? Solid(0x1C, 0x1C, 0x1E) : Solid(0xF5, 0xF5, 0xF7);
        r["FgDim"] = IsLight ? Solid(0x5C, 0x5C, 0x63) : Solid(0xB4, 0xB4, 0xBC);
        r["FgFaint"] = IsLight ? Solid(0x6E, 0x6E, 0x76) : Solid(0x8E, 0x8E, 0x96);
        r["Hover"] = IsLight ? Alpha(0x12, 0x00) : Alpha(0x1C, 0xFF);
        r["Soft"] = IsLight ? Alpha(0x12, 0x00) : Alpha(0x1E, 0xFF);
        r["Faint"] = IsLight ? Alpha(0x08, 0x00) : Alpha(0x0C, 0xFF);
        r["Clear"] = Brushes.Transparent;
        r["Track"] = Track;
        r["Accent"] = Accent;
        // Semua pilihan aksen cukup terang, jadi teks gelap paling terbaca di atasnya.
        r["OnAccent"] = Solid(0x0B, 0x0B, 0x0D);
        r["Surface"] = Surface;
        r["Panel"] = IsLight ? Solid(0xF7, 0xF7, 0xF9) : Solid(0x1A, 0x1A, 0x1D);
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
