using System.Globalization;

namespace Lekuk.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Parse(string hex) => new(Read(hex, 1), Read(hex, 3), Read(hex, 5));
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    public Rgb Mix(Rgb other, double amount) => new(Blend(R, other.R, amount), Blend(G, other.G, amount), Blend(B, other.B, amount));

    /// <summary>Luminans relatif menurut WCAG, 0 sampai 1.</summary>
    public double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);

    public double Contrast(Rgb other)
    {
        double a = Luminance, b = other.Luminance;
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static byte Read(string hex, int at) => byte.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    private static byte Blend(byte a, byte b, double k) => (byte)Math.Round(a + (b - a) * k);
    private static double Linear(byte v) => v / 255.0 is var x && x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
}

/// <summary>Warna latar notch dan warna teks yang tetap terbaca di atasnya, apa pun pilihan pengguna.</summary>
/// <param name="Top">Warna di tepi atas.</param>
/// <param name="Bottom">Sama dengan Top bila tanpa gradien.</param>
/// <param name="IsLight">Latarnya terang, jadi teksnya gelap.</param>
/// <param name="AccentText">Warna aksen yang cukup kontras untuk dipakai sebagai teks.</param>
public sealed record SurfaceTone(Rgb Top, Rgb Bottom, bool IsLight, Rgb Text, Rgb TextDim, Rgb TextFaint, Rgb Panel, Rgb AccentText)
{
    private static readonly Rgb Ink = new(0x1C, 0x1C, 0x1E), Paper = new(0xF5, 0xF5, 0xF7), Black = new(0, 0, 0), White = new(255, 255, 255);

    /// <param name="light">Tema terang; diabaikan untuk warna sendiri.</param>
    public static SurfaceTone From(AppSettings s, bool light)
    {
        bool own = s.Theme == NotchTheme.Custom;
        Rgb top = own ? Rgb.Parse(s.SurfaceColor) : light ? new(0xF7, 0xF7, 0xF9) : new(0x08, 0x08, 0x0A), accent = Rgb.Parse(s.Accent), second = Rgb.Parse(s.SurfaceColor2);
        if (own) light = s.SurfaceFill == SurfaceFill.Full ? (top.Luminance + second.Luminance) / 2 > 0.3 : top.Luminance > 0.3;
        Rgb bottom = s.SurfaceFill switch { SurfaceFill.Soft => top.Mix(accent, light ? 0.2 : 0.22), SurfaceFill.Full => second, _ => top };
        if (!own && s.SurfaceFill == SurfaceFill.Plain)
            return light
                ? new(top, bottom, true, Ink, new(0x5C, 0x5C, 0x63), new(0x6E, 0x6E, 0x76), top, Readable(accent, top, true))
                : new(top, bottom, false, Paper, new(0xB4, 0xB4, 0xBC), new(0x8E, 0x8E, 0x96), new(0x1A, 0x1A, 0x1D), accent);

        var text = light ? Ink : Paper;
        (top, bottom) = (Fit(top, text, light), Fit(bottom, text, light));
        // Bagian yang paling dekat dengan warna teks menentukan keterbacaan; tengah gradien bisa lebih gelap daripada kedua ujungnya.
        var hard = new[] { 0, 0.25, 0.5, 0.75, 1 }.Select(k => top.Mix(bottom, k)).MinBy(c => c.Contrast(text));
        return new(top, bottom, light, text, Fade(text, hard, 6), Fade(text, hard, 4.6), light ? top.Mix(White, 0.35) : top.Mix(White, 0.07), Readable(accent, hard, light));
    }

    /// <summary>Tema ini dengan latar yang diwarnai, misalnya oleh sampul lagu. Bottom berisi warnanya, sudah digelapkan atau diterangkan supaya teksnya terbaca.</summary>
    public SurfaceTone Tinted(Rgb color)
    {
        var glow = Fit(color, Text, IsLight, 6.5);
        return this with { Bottom = glow, TextDim = Fade(Text, glow, 5), TextFaint = Fade(Text, glow, 4.5), AccentText = Readable(AccentText, glow, IsLight) };
    }

    private static Rgb Readable(Rgb color, Rgb surface, bool light)
    {
        for (double k = 0; k < 1; k += 0.04)
            if (color.Mix(light ? Black : White, k) is var fitted && fitted.Contrast(surface) >= 4.5) return fitted;
        return light ? Black : White;
    }

    /// <summary>Warna yang terlalu dekat dengan warna teks digelapkan atau diterangkan secukupnya.</summary>
    private static Rgb Fit(Rgb color, Rgb text, bool light, double contrast = 8.5)
    {
        for (double k = 0; k < 1; k += 0.04)
            if (color.Mix(light ? White : Black, k) is var fitted && fitted.Contrast(text) >= contrast) return fitted;
        return light ? White : Black;
    }

    private static Rgb Fade(Rgb text, Rgb surface, double contrast)
    {
        for (double k = 0.45; k > 0; k -= 0.03)
            if (text.Mix(surface, k) is var faded && faded.Contrast(surface) >= contrast) return faded;
        return text;
    }
}
