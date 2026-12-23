using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Persegi dalam piksel fisik di layar.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Width, int Height)
{
    public bool Contains(int x, int y) => x >= Left && y >= Top && x < Left + Width && y < Top + Height;
}

/// <param name="Pixels">BGRX, 4 byte per piksel, baris dari atas.</param>
public sealed record ScreenImage(ScreenRect Bounds, byte[] Pixels);

public static class ScreenCapture
{
    /// <summary>Gambar seluruh layar dari semua monitor.</summary>
    /// <returns>Null bila Windows menolak, misalnya saat layar terkunci.</returns>
    public static ScreenImage? Grab()
    {
        var bounds = new ScreenRect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = 0;
        try
        {
            var info = new BITMAPINFO { Size = 40, Width = bounds.Width, Height = -bounds.Height, Planes = 1, BitCount = 32 };
            bitmap = CreateDIBSection(screen, ref info, 0, out nint bits, 0, 0);
            if (bitmap == 0) return null;
            nint old = SelectObject(memory, bitmap);
            bool ok = BitBlt(memory, 0, 0, bounds.Width, bounds.Height, screen, bounds.Left, bounds.Top, 0x00CC0020 | 0x40000000);
            GdiFlush();
            SelectObject(memory, old);
            if (!ok) return null;
            var pixels = new byte[bounds.Width * bounds.Height * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return new(bounds, pixels);
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    /// <summary>Jendela ini tidak ikut terlihat di tangkapan layar atau berbagi layar.</summary>
    public static bool SetHidden(nint hwnd, bool hidden) => SetWindowDisplayAffinity(hwnd, hidden ? 0x11u : 0);

    /// <summary>Jendela aplikasi lain yang terlihat, dari yang paling depan.</summary>
    public static IReadOnlyList<ScreenRect> Windows()
    {
        var found = new List<ScreenRect>();
        nint shell = GetShellWindow();
        EnumWindows((hwnd, _) =>
        {
            if (hwnd == shell || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == Environment.ProcessId) return true;
            if (DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4) == 0 && cloaked != 0) return true; // di desktop virtual lain
            if ((GetWindowLongPtr(hwnd, -20) & 0x20) != 0) return true; // lapisan tembus klik
            if (DwmGetWindowAttribute(hwnd, 9, out RECT r, 16) == 0 && r.Right - r.Left > 40 && r.Bottom - r.Top > 20)
                found.Add(new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            return true;
        }, 0);
        return found;
    }

    /// <summary>Menempatkan jendela tepat menutupi persegi ini, dalam piksel fisik.</summary>
    public static void Cover(nint hwnd, ScreenRect r) => SetWindowPos(hwnd, -1, r.Left, r.Top, r.Width, r.Height, 0x0010);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct BITMAPINFO { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, X, Y, Used, Important, Colors; }
    private delegate bool WindowProc(nint hwnd, nint data);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BITMAPINFO info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sx, int sy, uint operation);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowProc proc, nint data);
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out RECT value, int size);
}
