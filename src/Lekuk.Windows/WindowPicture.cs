using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Gambar kecil sebuah jendela, diambil dari salinan yang sudah dimiliki Windows sehingga aplikasinya tidak terganggu.</summary>
public static class WindowPicture
{
    /// <param name="most">Lebar terbesar hasilnya dalam piksel.</param>
    /// <returns>Piksel BGRA; null bila jendelanya diperkecil atau tidak mengizinkan.</returns>
    public static IconPixels? Read(nint hwnd, int most)
    {
        if (IsIconic(hwnd) || !IsWindowVisible(hwnd) || IsHungAppWindow(hwnd) || !GetWindowRect(hwnd, out var outer)) return null;
        int width = outer.Right - outer.Left, height = outer.Bottom - outer.Top;
        var seen = AppWindows.Bounds(hwnd);
        if (most < 1 || width <= 0 || height <= 0 || seen.Width < 40 || seen.Height < 40 || (long)width * height > 60_000_000) return null;
        // Batasi juga jendela potret agar bitmap tidak tumbuh tanpa batas.
        double scale = Math.Min(1, Math.Min((double)most / seen.Width, 1.5 * most / seen.Height));
        int small = Math.Max(1, (int)Math.Round(seen.Width * scale)), tall = Math.Max(1, (int)Math.Round(seen.Height * scale));
        nint screen = GetDC(0), full = 0, half = 0, large = 0, little = 0;
        try
        {
            (full, half) = (CreateCompatibleDC(screen), CreateCompatibleDC(screen));
            large = CreateCompatibleBitmap(screen, width, height);
            var header = new BITMAPINFOHEADER { Size = 40, Width = small, Height = -tall, Planes = 1, Bits = 32 };
            little = CreateDIBSection(screen, ref header, 0, out nint bits, 0, 0);
            if (large == 0 || little == 0) return null;
            SelectObject(full, large);
            SelectObject(half, little);
            if (!PrintWindow(hwnd, full, 2)) return null;
            SetStretchBltMode(half, 4); // rata-rata, bukan membuang piksel
            StretchBlt(half, 0, 0, small, tall, full, seen.Left - outer.Left, seen.Top - outer.Top, seen.Width, seen.Height, 0x00CC0020);
            GdiFlush();
            var pixels = new byte[small * tall * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            bool empty = true;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                empty &= (pixels[i] | pixels[i + 1] | pixels[i + 2]) == 0;
                pixels[i + 3] = 255;
            }
            return empty ? null : new(small, tall, pixels); // isi yang dilindungi datang hitam seluruhnya
        }
        finally
        {
            foreach (nint dc in new[] { full, half }) if (dc != 0) DeleteDC(dc);
            foreach (nint bitmap in new[] { large, little }) if (bitmap != 0) DeleteObject(bitmap);
            ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct BITMAPINFOHEADER { public uint Size; public int Width, Height; public ushort Planes, Bits; public uint Compression, ImageSize; public int X, Y; public uint Used, Important; }
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint hwnd, nint dc, uint flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BITMAPINFOHEADER header, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(nint dc, int x, int y, int width, int height, nint source, int sx, int sy, int sw, int sh, uint operation);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
