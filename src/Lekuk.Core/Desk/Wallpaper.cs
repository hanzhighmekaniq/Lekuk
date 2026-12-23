using System.Security.Cryptography;
using System.Text;

namespace Lekuk.Core.Desk;

public enum WallpaperKind { Gradient, Abstract, Photo, Pattern }
public enum WallpaperRotation { Off, Hourly, Daily }

public sealed record WallpaperPalette(string Name, params string[] Colors)
{
    /// <summary>Tiap palet berurutan dari gelap ke terang.</summary>
    public static readonly WallpaperPalette[] All =
    [
        new("Senja", "#1B1238", "#5B2A6E", "#C8446A", "#F58A5B", "#FFD18C"), new("Laut", "#04162E", "#0A3A66", "#1273A8", "#4CB8D4", "#C9F0EE"),
        new("Hutan", "#0B1F17", "#1D4634", "#3E7D52", "#8DBB6B", "#E9E6B0"), new("Lavender", "#1E1A3C", "#4B3F8F", "#8A78D6", "#C7B2F2", "#F4E3F5"),
        new("Bara", "#1C0A0C", "#5A1520", "#B3262B", "#F0662F", "#FFC15E"), new("Kabut", "#2A3440", "#55687A", "#8FA3B3", "#C5D0D6", "#F1EFEA"),
        new("Malam", "#05060F", "#11153A", "#27307A", "#4D64C9", "#A9C1FF"), new("Mangga", "#3A1C04", "#A4510B", "#F08C1B", "#FFC247", "#FFF0B8"),
        new("Toska", "#06232A", "#0C5560", "#159B97", "#6AD8BE", "#DDF7E3"), new("Mawar", "#2B0B1E", "#7A1E4B", "#D64B7F", "#F79BB4", "#FFE3E4"),
        new("Pasir", "#2E2218", "#6E543C", "#B5936B", "#DEC7A0", "#F7EEDC"), new("Grafit", "#0A0A0C", "#1F2025", "#3B3D45", "#6A6D78", "#A9ADB8"),
    ];
}

/// <param name="Grain">Kekuatan butiran, 0 sampai 100.</param>
public sealed record WallpaperRecipe(WallpaperKind Kind, int Palette, int Seed, int Grain);

public static class WallpaperPlan
{
    /// <summary>Penanda jangka waktu; wallpaper diganti saat nilainya berubah.</summary>
    public static string Period(DateTime now, WallpaperRotation rotation) => rotation switch
    {
        WallpaperRotation.Hourly => now.ToString("yyyyMMddHH"), WallpaperRotation.Daily => now.ToString("yyyyMMdd"), _ => "",
    };

    /// <summary>Resep untuk jangka waktu itu. Hasilnya selalu sama, jadi memulai ulang aplikasi tidak mengganti gambar.</summary>
    /// <param name="palette">-1 berarti paletnya ikut berganti.</param>
    public static WallpaperRecipe Recipe(WallpaperKind kind, int palette, int seed, int grain, string period)
    {
        int mix = period.Length == 0 ? seed : BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}|{period}"))) & int.MaxValue;
        return new(kind, palette < 0 ? mix % WallpaperPalette.All.Length : palette % WallpaperPalette.All.Length, mix, grain);
    }

    /// <summary>Foto untuk jangka waktu itu, bergiliran menurut nama berkas.</summary>
    public static string? Photo(IReadOnlyList<string> files, DateTime now, WallpaperRotation rotation)
    {
        if (files.Count == 0) return null;
        long turn = rotation switch { WallpaperRotation.Hourly => now.Ticks / TimeSpan.TicksPerHour, WallpaperRotation.Daily => now.Ticks / TimeSpan.TicksPerDay, _ => 0 };
        return files.Order(StringComparer.OrdinalIgnoreCase).ElementAt((int)(turn % files.Count));
    }
}

/// <summary>Melukis wallpaper piksel demi piksel, supaya gradasinya mulus tanpa garis-garis warna. Hasilnya BGRA tanpa bagian tembus pandang.</summary>
public static class WallpaperPainter
{
    private static readonly float[] Gamma = [.. Enumerable.Range(0, 8193).Select(i => i / 8192.0 is var x && x <= 0.0031308 ? (float)(x * 12.92 * 255) : (float)((1.055 * Math.Pow(i / 8192.0, 1 / 2.4) - 0.055) * 255))];

    public static byte[] Paint(WallpaperRecipe recipe, int width, int height)
    {
        var colors = WallpaperPalette.All[recipe.Palette].Colors.Select(Lab.From).ToArray();
        double aspect = width / (double)height, pixel = 1.0 / height;
        var random = new Random(recipe.Seed);
        Func<double, double, Lab> shade = recipe.Kind == WallpaperKind.Abstract ? Abstract(random, colors, aspect, pixel) : Gradient(random, colors, aspect);
        var pixels = new byte[width * height * 4];
        double grain = Strength(recipe.Grain);
        Parallel.For(0, height, y =>
        {
            int at = y * width * 4;
            for (int x = 0; x < width; x++, at += 4)
            {
                var (r, g, b) = shade((x + 0.5) * pixel, (y + 0.5) * pixel).ToLinear();
                // Butiran sangat halus selalu ada, supaya peralihan warna tidak tampak bertingkat.
                double noise = Noise(x, y, recipe.Seed) * grain + (Noise(x, y, recipe.Seed + 7) - Noise(x, y, recipe.Seed + 13)) * 0.7;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (Byte(b, noise), Byte(g, noise), Byte(r, noise), 255);
            }
        });
        return pixels;
    }

    /// <summary>Menambah butiran pada foto.</summary>
    public static void AddGrain(byte[] pixels, int width, int grain, int seed)
    {
        if (grain <= 0) return;
        double strength = Strength(grain);
        Parallel.For(0, pixels.Length / 4 / width, y =>
        {
            int at = y * width * 4;
            for (int x = 0; x < width; x++, at += 4)
            {
                double noise = Noise(x, y, seed) * strength;
                for (int c = 0; c < 3; c++) pixels[at + c] = (byte)Math.Clamp(pixels[at + c] + noise, 0, 255);
            }
        });
    }

    /// <summary>
    /// Mengulang gambar sebagai pola di atas latar. Gambar tanpa bagian tembus pandang dirapatkan dan dicerminkan supaya sambungannya tidak terlihat;
    /// yang tembus pandang, misalnya logo, diberi jarak dan disusun berselang-seling.
    /// </summary>
    /// <param name="tile">BGRA dengan alfa yang sudah dikalikan.</param>
    public static void AddPattern(byte[] pixels, int width, byte[] tile, int tileWidth, int tileHeight)
    {
        bool solid = true;
        for (int i = 3; i < tile.Length && solid; i += 4) solid = tile[i] == 255;
        int stepX = solid ? tileWidth : tileWidth * 8 / 5, stepY = solid ? tileHeight : tileHeight * 8 / 5;
        Parallel.For(0, pixels.Length / 4 / width, y =>
        {
            int row = y / stepY, inY = y % stepY;
            if (inY >= tileHeight) return;
            if (solid && row % 2 == 1) inY = tileHeight - 1 - inY;
            int at = y * width * 4;
            for (int x = 0; x < width; x++, at += 4)
            {
                int shifted = x + (solid || row % 2 == 0 ? 0 : stepX / 2), column = shifted / stepX, inX = shifted % stepX;
                if (inX >= tileWidth) continue;
                if (solid && column % 2 == 1) inX = tileWidth - 1 - inX;
                int from = (inY * tileWidth + inX) * 4, keep = 255 - tile[from + 3];
                for (int c = 0; c < 3; c++) pixels[at + c] = (byte)Math.Min(255, tile[from + c] + pixels[at + c] * keep / 255);
            }
        });
    }

    private static double Strength(int grain) => Math.Clamp(grain, 0, 100) / 100.0 * 46;

    private static byte Byte(double linear, double noise) => (byte)Math.Clamp(Gamma[(int)(Math.Clamp(linear, 0, 1) * 8192)] + noise + 0.5, 0, 255);

    /// <returns>Nilai acak -0,5 sampai 0,5 yang tetap untuk tiap piksel.</returns>
    private static double Noise(int x, int y, int seed)
    {
        uint h = unchecked((uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u);
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        h = unchecked((h ^ (h >> 16)) * 2654435761u);
        return ((h ^ (h >> 15)) & 0xFFFF) / 65535.0 - 0.5;
    }

    private static Lab At(Lab[] colors, double t)
    {
        t = Math.Clamp(t, 0, 1) * (colors.Length - 1);
        int i = Math.Min((int)t, colors.Length - 2);
        return Lab.Mix(colors[i], colors[i + 1], t - i);
    }

    /// <summary>Beberapa gumpalan warna lembut yang saling melebur.</summary>
    private static Func<double, double, Lab> Gradient(Random random, Lab[] colors, double aspect)
    {
        double Next(double from, double to) => from + random.NextDouble() * (to - from);
        // Warna gelap mendapat bagian lebih luas, supaya ikon dan teks di desktop tetap terbaca.
        double[] share = [0.02, 0.2, 0.42, 0.63, 0.86, 0.3];
        var blobs = share.Select((q, i) => (X: aspect * (0.5 + 0.55 * Math.Cos(i * 2.4 + Next(-0.5, 0.5))), Y: 0.5 + 0.55 * Math.Sin(i * 2.4 + Next(-0.5, 0.5)), Tight: 1 / Math.Pow(Next(0.42, 0.66), 2), Color: At(colors, q))).ToArray();
        double turn = Next(0, Math.Tau), a = Next(0, Math.Tau), b = Next(0, Math.Tau);
        (double cos, double sin) = (Math.Cos(turn), Math.Sin(turn));
        for (int i = 0; i < blobs.Length; i++)
        {
            double dx = blobs[i].X - aspect / 2, dy = blobs[i].Y - 0.5;
            blobs[i] = blobs[i] with { X = aspect / 2 + dx * cos - dy * sin, Y = 0.5 + dx * sin + dy * cos };
        }
        return (x, y) =>
        {
            double u = x + 0.13 * Math.Sin(3.1 * y + a) + 0.05 * Math.Sin(6.2 * y + b), v = y + 0.12 * Math.Sin(2.6 * x + b) + 0.04 * Math.Sin(5.1 * x + a);
            double sum = 0, L = 0, A = 0, B = 0;
            foreach (var blob in blobs)
            {
                double w = Math.Exp(-((u - blob.X) * (u - blob.X) + (v - blob.Y) * (v - blob.Y)) * blob.Tight) + 1e-5;
                sum += w; L += w * blob.Color.L; A += w * blob.Color.A; B += w * blob.Color.B;
            }
            return new(L / sum, A / sum, B / sum);
        };
    }

    private static Func<double, double, Lab> Abstract(Random random, Lab[] colors, double aspect, double pixel) => random.Next(3) switch
    {
        0 => Waves(random, colors, pixel), 1 => Circles(random, colors, aspect, pixel), _ => Ridges(random, colors, aspect, pixel),
    };

    // Lapisan seperti potongan kertas: tiap lapisan menutup yang di belakangnya dan menjatuhkan bayangan tipis.
    private static Lab Cover(Lab below, Lab layer, double depth, double pixel)
    {
        double shown = Math.Clamp(depth / pixel + 0.5, 0, 1);
        if (shown < 1) below = below with { L = below.L * (1 - 0.3 * Math.Exp(Math.Min(0, depth) * 15)) };
        if (shown > 0) layer = layer with { L = layer.L + 0.045 * Math.Exp(-Math.Max(0, depth) * 9) };
        return shown <= 0 ? below : shown >= 1 ? layer : Lab.Mix(below, layer, shown);
    }

    private static Func<double, double, Lab> Waves(Random random, Lab[] colors, double pixel)
    {
        const int count = 6;
        double angle = (random.NextDouble() - 0.5) * 0.9, cos = Math.Cos(angle), sin = Math.Sin(angle);
        bool fromLight = random.Next(2) == 0;
        var layers = Enumerable.Range(0, count).Select(i => (Base: 0.14 + i * 0.155 + (random.NextDouble() - 0.5) * 0.05, A1: 0.05 + random.NextDouble() * 0.06, F1: 1.6 + random.NextDouble() * 1.6, P1: random.NextDouble() * Math.Tau,
            A2: 0.02 + random.NextDouble() * 0.025, F2: 3.6 + random.NextDouble() * 2.6, P2: random.NextDouble() * Math.Tau, Color: At(colors, fromLight ? 0.92 - i * 0.165 : 0.1 + i * 0.165))).ToArray();
        Lab back = At(colors, fromLight ? 1 : 0), glow = At(colors, fromLight ? 0.8 : 0.16);
        return (x, y) =>
        {
            double s = x * cos + y * sin, t = y * cos - x * sin + sin * 0.8;
            var color = Lab.Mix(back, glow, Math.Clamp(t * 2.2, 0, 1));
            foreach (var w in layers) color = Cover(color, w.Color, t - (w.Base + w.A1 * Math.Sin(w.F1 * s + w.P1) + w.A2 * Math.Sin(w.F2 * s + w.P2)), pixel);
            return color;
        };
    }

    private static Func<double, double, Lab> Circles(Random random, Lab[] colors, double aspect, double pixel)
    {
        const int count = 7;
        double startX = aspect * (random.Next(2) == 0 ? 0.12 : 0.88), startY = random.Next(2) == 0 ? 0.05 : 0.95, endX = aspect - startX * 0.72, endY = 0.5 + (random.NextDouble() - 0.5) * 0.5;
        bool toLight = random.Next(2) == 0;
        var discs = Enumerable.Range(0, count).Select(i => i / (count - 1.0)).Select(q => (X: startX + (endX - startX) * q * 0.62, Y: startY + (endY - startY) * q * 0.62,
            Radius: 1.42 * aspect / 1.6 * (1 - q) + 0.13, Color: At(colors, toLight ? 0.1 + q * 0.82 : 0.86 - q * 0.78))).ToArray();
        Lab back = At(colors, toLight ? 0 : 1);
        return (x, y) =>
        {
            var color = back;
            foreach (var d in discs) color = Cover(color, d.Color, d.Radius - Math.Sqrt((x - d.X) * (x - d.X) + (y - d.Y) * (y - d.Y)), pixel);
            return color;
        };
    }

    /// <summary>Punggung bukit berlapis di bawah langit; yang jauh lebih pudar.</summary>
    private static Func<double, double, Lab> Ridges(Random random, Lab[] colors, double aspect, double pixel)
    {
        const int count = 6;
        int columns = (int)Math.Ceiling(aspect / pixel) + 2;
        double sunX = aspect * (0.2 + random.NextDouble() * 0.6), sunY = 0.2 + random.NextDouble() * 0.16, sunRadius = 0.05 + random.NextDouble() * 0.04;
        var layers = new (Lab Color, double Foot, float[] Edge)[count];
        for (int i = 0; i < count; i++)
        {
            double level = 0.6 + i * 0.095, height = 0.42 - 0.025 * i, frequency = 1.15 + i * 0.3;
            var points = Enumerable.Range(0, 512).Select(_ => random.NextDouble()).ToArray();
            var edge = new float[columns];
            for (int c = 0; c < columns; c++) edge[c] = (float)(level - height * (Fractal(points, c * pixel * frequency) - 0.3));
            layers[i] = (At(colors, 0.7 - i * 0.138), level - height * 0.42, edge);
        }
        Lab top = At(colors, 0.5), horizon = At(colors, 0.96), sun = At(colors, 1);
        return (x, y) =>
        {
            var color = Lab.Mix(top, horizon, Math.Pow(Math.Clamp(y / 0.62, 0, 1), 1.1));
            double toSun = Math.Sqrt((x - sunX) * (x - sunX) + (y - sunY) * (y - sunY));
            color = Lab.Mix(color, sun, 0.55 * Math.Exp(-Math.Max(0, toSun - sunRadius) * 7));
            color = Lab.Mix(color, sun with { L = Math.Min(1, sun.L + 0.03) }, Math.Clamp((sunRadius - toSun) / pixel + 0.5, 0, 1));
            int column = Math.Min((int)(x / pixel), columns - 1);
            foreach (var (tone, foot, edge) in layers)
            {
                double depth = y - edge[column], shown = Math.Clamp(depth / (pixel * 1.5) + 0.5, 0, 1);
                // Puncaknya jelas, kakinya tenggelam dalam kabut.
                if (shown > 0) color = Lab.Mix(color, Lab.Mix(tone, horizon, 0.42 * Math.Clamp((y - foot) * 2.4, 0, 1)), shown);
            }
            return color;
        };
    }

    private static double Fractal(double[] points, double x)
    {
        double sum = 0, size = 0.5;
        for (int octave = 0; octave < 6; octave++, size *= 0.5, x = x * 2 + 11.3)
        {
            int i = (int)x;
            double t = x - i;
            t = t * t * (3 - 2 * t);
            double value = 1 - Math.Abs(2 * (points[i % 512] * (1 - t) + points[(i + 1) % 512] * t) - 1); // dilipat supaya puncaknya runcing
            sum += size * value * value;
        }
        return sum;
    }
}
