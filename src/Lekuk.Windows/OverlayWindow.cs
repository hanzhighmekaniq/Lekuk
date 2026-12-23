using System.Runtime.InteropServices;

namespace Lekuk.Windows;

public static class OverlayWindow
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>Jendela tidak merebut fokus dan tidak muncul di Alt+Tab.</summary>
    public static void MakeOverlay(nint hwnd) => Change(hwnd, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, true);

    /// <summary>Diperlukan sementara saat pengguna mengetik di jendela overlay.</summary>
    public static void SetActivatable(nint hwnd, bool value) => Change(hwnd, WS_EX_NOACTIVATE, !value);

    /// <summary>Klik diteruskan ke jendela di bawahnya.</summary>
    public static void SetClickThrough(nint hwnd, bool value) => Change(hwnd, WS_EX_TRANSPARENT, value);

    /// <summary>Memindahkan jendela (piksel fisik) dan menjaganya tetap paling atas.</summary>
    public static void MoveTopmost(nint hwnd, int x, int y) =>
        SetWindowPos(hwnd, -1, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);

    public static nint Foreground() => GetForegroundWindow();
    public static void Activate(nint hwnd) { if (hwnd != 0) SetForegroundWindow(hwnd); }

    private static void Change(nint hwnd, long flags, bool on)
    {
        long style = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)(on ? style | flags : style & ~flags));
    }

    private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
