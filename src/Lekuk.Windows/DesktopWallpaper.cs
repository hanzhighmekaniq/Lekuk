using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Lekuk.Windows;

/// <param name="Id">Alamat perangkat monitor menurut Windows.</param>
/// <param name="Path">Kosong berarti monitor ini memakai warna polos.</param>
public sealed record MonitorWallpaper(string Id, string Path, int Width, int Height, bool IsPrimary, int Left = 0, int Top = 0);

/// <summary>Wallpaper desktop per monitor. Pemanggilannya bisa memakan ratusan milidetik, jadi jangan dari thread tampilan.</summary>
public static class DesktopWallpaper
{
    public const int Fill = 4;

    public static IReadOnlyList<MonitorWallpaper> Read() => Use(w =>
    {
        var found = new List<MonitorWallpaper>();
        w.GetMonitorDevicePathCount(out uint count);
        for (uint i = 0; i < count; i++)
        {
            w.GetMonitorDevicePathAt(i, out string id);
            // Monitor yang pernah terpasang ikut terdaftar; yang tidak aktif tidak punya ukuran.
            if (w.GetMonitorRECT(id, out var r) != 0 || r.Right <= r.Left) continue;
            w.GetWallpaper(id, out string path);
            found.Add(new(id, path ?? "", r.Right - r.Left, r.Bottom - r.Top, r is { Left: 0, Top: 0 }, r.Left, r.Top));
        }
        return found;
    });

    /// <param name="monitor">Null berarti semua monitor sekaligus.</param>
    /// <returns>Salah bila Windows menolak, misalnya karena kebijakan perusahaan.</returns>
    public static bool Set(string? monitor, string path) => Use(w => w.SetWallpaper(monitor, path) == 0);

    public static int Position { get => Use(w => { w.GetPosition(out int p); return p; }); set => Use(w => w.SetPosition(value)); }

    /// <summary>Warna desktop bila tanpa gambar.</summary>
    public static (byte R, byte G, byte B) Background => Use(w => { w.GetBackgroundColor(out uint c); return ((byte)c, (byte)(c >> 8), (byte)(c >> 16)); });

    /// <summary>Windows sedang mengganti wallpaper sendiri: slideshow atau Windows Spotlight.</summary>
    public static bool IsManagedByWindows()
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\DesktopSpotlight\Settings", "EnabledState", 0) is 1) return true;
        return Use(w => w.GetStatus(out int state) == 0 && (state & 2) != 0); // DSS_SLIDESHOW
    }

    /// <summary>Daftar gambar terbaru di Pengaturan Windows. Setiap wallpaper yang dipasang menggeser isinya, jadi perlu ikut disimpan dan dipulihkan.</summary>
    public static string[] Recent
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RecentKey);
            return key is null ? [] : [.. Enumerable.Range(0, RecentCount).Select(i => key.GetValue(RecentName(i)) as string).OfType<string>()];
        }
        set
        {
            using var key = Registry.CurrentUser.OpenSubKey(RecentKey, true);
            for (int i = 0; key is not null && i < RecentCount; i++)
                if (i < value.Length) key.SetValue(RecentName(i), value[i]); else key.DeleteValue(RecentName(i), false);
        }
    }

    private const string RecentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
    private const int RecentCount = 5;
    private static string RecentName(int index) => $"BackgroundHistoryPath{index}";

    private static T Use<T>(Func<IDesktopWallpaper, T> use)
    {
        var wallpaper = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"))!)!;
        try { return use(wallpaper); }
        finally { Marshal.ReleaseComObject(wallpaper); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
        [PreserveSig] int GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitor);
        [PreserveSig] int GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out RECT rect);
        [PreserveSig] int SetBackgroundColor(uint color);
        [PreserveSig] int GetBackgroundColor(out uint color);
        [PreserveSig] int SetPosition(int position);
        [PreserveSig] int GetPosition(out int position);
        [PreserveSig] int SetSlideshow(nint items);
        [PreserveSig] int GetSlideshow(out nint items);
        [PreserveSig] int SetSlideshowOptions(int options, uint tick);
        [PreserveSig] int GetSlideshowOptions(out int options, out uint tick);
        [PreserveSig] int AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitor, int direction);
        [PreserveSig] int GetStatus(out int state);
        [PreserveSig] int Enable(bool enable);
    }
}

public static class IdleTime
{
    /// <summary>Lama sejak mouse atau keyboard terakhir disentuh.</summary>
    public static TimeSpan Read()
    {
        var info = new LASTINPUTINFO { Size = 8 };
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
    }

    /// <summary>Ada aplikasi yang meminta layar tetap menyala, misalnya pemutar video atau presentasi.</summary>
    public static bool IsScreenInUse() => CallNtPowerInformation(16, 0, 0, out uint state, 4) == 0 && (state & 2) != 0;

    [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint Size, Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("powrprof.dll")] private static extern uint CallNtPowerInformation(int level, nint input, uint inputLength, out uint output, uint outputLength);
}
