namespace Lekuk.Core.Media;

/// <summary>Warna yang paling terasa dari sampul album.</summary>
public static class CoverColor
{
    private const int Hues = 12;

    /// <param name="pixels">Piksel BGRA dari sampul yang sudah dikecilkan.</param>
    public static Rgb? Of(ReadOnlySpan<byte> pixels)
    {
        if (pixels.Length < 4) return null;
        Span<double> weight = stackalloc double[Hues], red = stackalloc double[Hues], green = stackalloc double[Hues], blue = stackalloc double[Hues];
        double r = 0, g = 0, b = 0, colorful = 0;
        int count = pixels.Length / 4;
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            double cb = pixels[i], cg = pixels[i + 1], cr = pixels[i + 2], high = Math.Max(cr, Math.Max(cg, cb)), low = Math.Min(cr, Math.Min(cg, cb));
            (r, g, b) = (r + cr, g + cg, b + cb);
            if (high <= 0) continue;
            // Warna pekat yang tidak nyaris hitam paling menentukan kesannya.
            double w = (high - low) / high * (high / 255);
            colorful += w;
            double hue = high == low ? 0 : high == cr ? (cg - cb) / (high - low) : high == cg ? 2 + (cb - cr) / (high - low) : 4 + (cr - cg) / (high - low);
            int at = (int)((hue + 6) % 6 / 6 * Hues) % Hues;
            weight[at] += w; red[at] += w * cr; green[at] += w * cg; blue[at] += w * cb;
        }
        // Sampul hitam putih: rata-ratanya saja.
        if (colorful / count < 0.04) return Rounded(r / count, g / count, b / count);
        int best = 0;
        for (int i = 1; i < Hues; i++) if (weight[i] > weight[best]) best = i;
        return Rounded(red[best] / weight[best], green[best] / weight[best], blue[best] / weight[best]);
    }

    private static Rgb Rounded(double r, double g, double b) => new((byte)Math.Round(r), (byte)Math.Round(g), (byte)Math.Round(b));
}
