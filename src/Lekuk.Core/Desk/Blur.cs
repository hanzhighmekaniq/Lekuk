namespace Lekuk.Core.Desk;

/// <summary>Buram halus untuk latar kaca, langsung pada piksel BGRA.</summary>
public static class Blur
{
    /// <summary>Tiga kali buram kotak hampir sama dengan buram Gauss, tetapi lamanya tidak bergantung pada jari-jari.</summary>
    /// <param name="saturation">Warna sedikit dikuatkan supaya tidak kusam setelah diratakan.</param>
    public static void Soften(byte[] pixels, int width, int height, int radius, double saturation = 1.35)
    {
        if (radius > 0)
        {
            var other = new byte[pixels.Length];
            for (int i = 0; i < 3; i++)
            {
                Pass(pixels, other, width, height, 4, width * 4, radius);
                Pass(other, pixels, height, width, width * 4, 4, radius);
            }
        }
        for (int i = 0; i < pixels.Length; i += 4)
        {
            double gray = pixels[i] * 0.0722 + pixels[i + 1] * 0.7152 + pixels[i + 2] * 0.2126;
            for (int c = 0; c < 3; c++) pixels[i + c] = (byte)Math.Clamp(Math.Round(gray + (pixels[i + c] - gray) * saturation), 0, 255);
            pixels[i + 3] = 255;
        }
    }

    private static void Pass(byte[] from, byte[] to, int length, int lines, int step, int stride, int radius)
    {
        int count = radius * 2 + 1;
        for (int line = 0; line < lines; line++)
            for (int channel = 0; channel < 3; channel++)
            {
                int start = line * stride + channel, sum = 0;
                for (int k = -radius; k <= radius; k++) sum += from[start + Math.Clamp(k, 0, length - 1) * step];
                for (int i = 0; i < length; i++)
                {
                    to[start + i * step] = (byte)((sum + count / 2) / count);
                    sum += from[start + Math.Min(i + radius + 1, length - 1) * step] - from[start + Math.Max(i - radius, 0) * step];
                }
            }
    }
}
