using System.Runtime.InteropServices;

namespace Lekuk.Windows;

public static class OverlayWindow
{
    /// <summary>Jendela tidak merebut fokus dan tidak muncul di Alt+Tab.</summary>
    public static void MakeOverlay(nint hwnd)
    {
        const int GWL_EXSTYLE = -20;
        const long WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE,
            (nint)(GetWindowLongPtr(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
    }

    /// <summary>Memindahkan jendela (piksel fisik) dan menjaganya tetap paling atas.</summary>
    public static void MoveTopmost(nint hwnd, int x, int y)
    {
        const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;
        SetWindowPos(hwnd, -1, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
