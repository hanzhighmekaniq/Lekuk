using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Batas monitor dalam piksel fisik.</summary>
public readonly record struct MonitorBounds(int Left, int Top, int Width, int Height, string Device);

/// <summary>Bagian monitor di luar taskbar, dalam piksel fisik.</summary>
public readonly record struct WorkArea(string Device, int Left, int Top, int Width, int Height, double Scale, bool IsPrimary);

public static class DisplayInfo
{
    public static MonitorBounds Primary() => Read(MonitorFromPoint(default, 1));

    /// <summary>Monitor bernama ini, atau yang utama bila sedang tidak terpasang.</summary>
    public static MonitorBounds Named(string device) => device.Length > 0 && All().FirstOrDefault(m => m.Device == device) is { Width: > 0 } found ? found : Primary();

    /// <summary>Letak mouse dalam piksel fisik.</summary>
    public static (int X, int Y) Cursor() => GetCursorPos(out var at) ? (at.X, at.Y) : default;

    /// <summary>Monitor tempat mouse berada.</summary>
    public static MonitorBounds AtCursor() => Read(MonitorFromPoint(GetCursorPos(out var at) ? at : default, 2));

    public static IReadOnlyList<MonitorBounds> All()
    {
        var found = new List<MonitorBounds>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) => { found.Add(Read(monitor)); return true; }, 0);
        return found;
    }

    public static IReadOnlyList<WorkArea> WorkAreas()
    {
        var found = new List<WorkArea>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (!GetMonitorInfo(monitor, ref info)) return true;
            double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
            RECT r = info.rcWork;
            found.Add(new(info.szDevice, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, scale, (info.dwFlags & 1) != 0));
            return true;
        }, 0);
        return found;
    }

    /// <summary>Skala tampilan monitor ini; 1,25 berarti 125%.</summary>
    public static double ScaleOf(MonitorBounds monitor) =>
        GetDpiForMonitor(MonitorFromPoint(new POINT { X = monitor.Left + 1, Y = monitor.Top + 1 }, 2), 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;

    public static int RefreshRate(string device)
    {
        var mode = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        return EnumDisplaySettings(device, -1, ref mode) ? (int)mode.dmDisplayFrequency : 0;
    }

    /// <summary>Jendela aplikasi lain yang menutupi seluruh monitor ini, juga saat pengguna sedang memakai monitor lain; 0 bila tidak ada.</summary>
    public static nint FullscreenWindow(MonitorBounds monitor)
    {
        nint front = GetForegroundWindow(), found = 0;
        if (IsApp(front) && Covers(front, monitor)) return front;
        // Jendela aktifnya di monitor lain atau hanya panel kecil: yang menentukan adalah aplikasi terdepan di monitor ini.
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || !Touches(hwnd, monitor) || !IsApp(hwnd)) return true;
            const long ToolWindow = 0x80, NoActivate = 0x08000000, Transparent = 0x20, Topmost = 0x8;
            long style = GetWindowLongPtr(hwnd, -20);
            if ((style & (ToolWindow | NoActivate | Transparent)) != 0 || DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if (Covers(hwnd, monitor)) found = hwnd;
            else if ((style & Topmost) != 0) return true; // panel kecil yang selalu di atas
            return false;
        }, 0);
        return found;
    }

    /// <summary>Aplikasi yang sedang dipakai memenuhi monitornya, di monitor mana pun.</summary>
    public static bool IsForegroundFullscreen() => GetForegroundWindow() is var front && IsApp(front) && All().Any(m => Covers(front, m));

    private static bool IsApp(nint hwnd)
    {
        if (hwnd == 0 || hwnd == GetShellWindow()) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == Environment.ProcessId) return false;
        var name = new char[64];
        int length = GetClassName(hwnd, name, name.Length);
        return new string(name, 0, length) is not ("WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    private static bool Covers(nint hwnd, MonitorBounds m) => GetWindowRect(hwnd, out RECT r)
        && r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Left + m.Width && r.Bottom >= m.Top + m.Height && !IsMaximized(hwnd, m);

    private static bool Touches(nint hwnd, MonitorBounds m) => GetWindowRect(hwnd, out RECT r)
        && r.Left < m.Left + m.Width && r.Right > m.Left && r.Top < m.Top + m.Height && r.Bottom > m.Top && r.Right > r.Left && r.Bottom > r.Top;

    // Jendela maksimal biasa juga menutupi monitor saat taskbar bersembunyi. Aplikasi yang menggambar bingkainya sendiri tidak punya judul Windows,
    // jadi bedanya dengan layar penuh hanya terlihat bila area kerjanya lebih kecil dari monitornya.
    private static bool IsMaximized(nint hwnd, MonitorBounds m)
    {
        const long Caption = 0x00C00000, Sizable = 0x00040000, Maximized = 0x01000000;
        long style = GetWindowLongPtr(hwnd, -16);
        return (style & Maximized) != 0 && ((style & Caption) == Caption || (style & Sizable) != 0 && IsAllWorkArea(m));
    }

    private static bool IsAllWorkArea(MonitorBounds m)
    {
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        return GetMonitorInfo(MonitorFromPoint(new POINT { X = m.Left + 1, Y = m.Top + 1 }, 2), ref info)
            && (info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom) == (info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom);
    }

    private static MonitorBounds Read(nint monitor)
    {
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        if (!GetMonitorInfo(monitor, ref info))
            throw new InvalidOperationException("Informasi monitor tidak dapat dibaca.");
        RECT r = info.rcMonitor;
        return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, info.szDevice);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor, rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2;
        public uint dmPanningWidth, dmPanningHeight;
    }

    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    private delegate bool WindowProc(nint hwnd, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowProc proc, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
    private delegate bool MonitorProc(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint data);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT at);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MONITORINFOEX info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE data);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, [Out] char[] name, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
}
