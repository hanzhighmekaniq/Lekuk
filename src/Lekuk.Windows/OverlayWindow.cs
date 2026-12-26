using System.Runtime.InteropServices;
using Lekuk.Core;

namespace Lekuk.Windows;

public static class OverlayWindow
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>Jendela tidak merebut fokus dan tidak muncul di Alt+Tab.</summary>
    public static void MakeOverlay(nint hwnd) => Change(hwnd, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, true);

    /// <summary>Jendela boleh mengambil fokus, tetapi tidak muncul di Alt+Tab.</summary>
    public static void SetToolWindow(nint hwnd) => Change(hwnd, WS_EX_TOOLWINDOW, true);

    /// <summary>Diperlukan sementara saat pengguna mengetik di jendela overlay.</summary>
    public static void SetActivatable(nint hwnd, bool value) => Change(hwnd, WS_EX_NOACTIVATE, !value);

    public static bool IsActivatable(nint hwnd) => (GetWindowLongPtr(hwnd, GWL_EXSTYLE) & WS_EX_NOACTIVATE) == 0;

    /// <summary>Klik diteruskan ke jendela di bawahnya.</summary>
    public static void SetClickThrough(nint hwnd, bool value) => Change(hwnd, WS_EX_TRANSPARENT, value);

    public static bool IsClickThrough(nint hwnd) => (GetWindowLongPtr(hwnd, GWL_EXSTYLE) & WS_EX_TRANSPARENT) != 0;

    /// <summary>Memindahkan jendela (piksel fisik) dan menjaganya tetap paling atas.</summary>
    public static void MoveTopmost(nint hwnd, int x, int y) =>
        SetWindowPos(hwnd, -1, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);

    /// <summary>Memindahkan jendela tanpa mengubah urutannya.</summary>
    public static void Move(nint hwnd, int x, int y) => SetWindowPos(hwnd, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER);

    public static (int X, int Y) Position(nint hwnd) => GetWindowRect(hwnd, out var r) ? (r.Left, r.Top) : default;

    public static void SetTopmost(nint hwnd, bool on) => SetWindowPos(hwnd, on ? -1 : -2, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);

    /// <summary>Di atas semua jendela biasa, tetapi di belakang semua jendela lain yang juga selalu di atas, misalnya notch dan Pusat Kontrol.</summary>
    public static void SetLowestTopmost(nint hwnd)
    {
        // Windows menaruh jendela yang baru dijadikan selalu di atas di urutan paling depan, jadi sesudahnya harus dimundurkan.
        if (!AppWindows.IsTopmost(hwnd)) SetTopmost(hwnd, true);
        nint last = 0, at = GetTopWindow(0);
        for (int i = 0; at != 0 && i < 5000; i++, at = GetWindow(at, 2)) if (AppWindows.IsTopmost(at)) last = at;
        if (last == 0 || last == hwnd) return;
        PlaceBelow(hwnd, last);
        if (!AppWindows.IsTopmost(hwnd)) SetTopmost(hwnd, true); // lebih baik terlalu depan daripada tertutup desktop
    }

    /// <summary>Menaruh jendela tepat di belakang jendela lain; ikut selalu di atas bila jendela itu juga.</summary>
    public static void PlaceBelow(nint hwnd, nint above) => SetWindowPos(hwnd, above, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);

    public static bool IsAbove(nint hwnd, nint other)
    {
        while ((other = GetWindow(other, 3)) != 0) if (other == hwnd) return true;
        return false;
    }

    /// <summary>Menaruh jendela di bawah semua jendela lain, tepat di atas desktop.</summary>
    public static void SendToBottom(nint hwnd) => SetWindowPos(hwnd, 1, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);

    /// <summary>Dipakai pada WM_WINDOWPOSCHANGING: apa pun yang mengubah urutannya, jendela tetap paling bawah.</summary>
    public static void KeepAtBottom(nint windowPos)
    {
        var p = Marshal.PtrToStructure<WINDOWPOS>(windowPos);
        if ((p.Flags & SWP_NOZORDER) != 0) return;
        p.After = 1;
        Marshal.StructureToPtr(p, windowPos, false);
    }

    /// <summary>Sudut membulat dan bayangan bawaan Windows 11; di Windows 10 tidak berpengaruh.</summary>
    public static void RoundCorners(nint hwnd)
    {
        int round = 2;
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
    }

    /// <summary>Mewarnai bingkai bawaan tanpa mengganti tombol atau area seret Windows.</summary>
    public static void SetTitleBar(nint hwnd, bool dark, Rgb? background, Rgb? text, Rgb? border)
    {
        const int ImmersiveDarkMode = 20, BorderColor = 34, CaptionColor = 35, TextColor = 36;
        Set(ImmersiveDarkMode, dark ? 1 : 0);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        Set(CaptionColor, ColorRef(background));
        Set(TextColor, ColorRef(text));
        Set(BorderColor, ColorRef(border));

        // COLORREF berurutan 0x00BBGGRR. -1 mengembalikan warna pilihan Windows.
        static int ColorRef(Rgb? color) => color is { } c ? c.R | c.G << 8 | c.B << 16 : -1;
        void Set(int attribute, int value) => DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
    }

    public static nint Foreground() => GetForegroundWindow();
    public static void Activate(nint hwnd) { if (hwnd != 0) SetForegroundWindow(hwnd); }

    private static void Change(nint hwnd, long flags, bool on)
    {
        long style = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)(on ? style | flags : style & ~flags));
    }

    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint which);
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint hwnd);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
    [StructLayout(LayoutKind.Sequential)] private struct WINDOWPOS { public nint Window, After; public int X, Y, Width, Height; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
