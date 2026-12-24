using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Panel ikon tersembunyi milik Windows.</summary>
public static class TrayPanel
{
    public static bool IsOpen => Find() != 0;

    public static bool WaitOpen(int milliseconds)
    {
        for (long end = Environment.TickCount64 + milliseconds; Environment.TickCount64 < end; Thread.Sleep(10)) if (IsOpen) return true;
        return IsOpen;
    }

    /// <summary>Memindahkannya ke dekat ikon yang diklik; bawaannya selalu di pojok kanan bawah.</summary>
    /// <param name="icon">Letak ikonnya di layar, dalam piksel.</param>
    public static void MoveBeside(ScreenRect icon, bool above)
    {
        nint hwnd = Find();
        if (hwnd == 0 || !GetWindowRect(hwnd, out var panel)) return;
        var middle = new POINT { X = icon.Left + icon.Width / 2, Y = icon.Top + icon.Height / 2 };
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromPoint(middle, 2), ref info)) return;
        const int Gap = 8;
        int width = panel.Right - panel.Left, height = panel.Bottom - panel.Top;
        int x = Math.Clamp(middle.X - width / 2, info.Monitor.Left + Gap, Math.Max(info.Monitor.Left + Gap, info.Monitor.Right - width - Gap));
        int y = above ? icon.Top - height - Gap : icon.Top + icon.Height + Gap;
        SetWindowPos(hwnd, 0, x, Math.Clamp(y, info.Monitor.Top, Math.Max(info.Monitor.Top, info.Monitor.Bottom - height)), 0, 0, 0x15); // ukuran, urutan, dan fokusnya tetap
    }

    private static nint Find()
    {
        foreach (string type in new[] { "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow" })
            if (FindWindow(type, null) is var hwnd and not 0 && IsWindowVisible(hwnd)) return hwnd;
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string type, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}
