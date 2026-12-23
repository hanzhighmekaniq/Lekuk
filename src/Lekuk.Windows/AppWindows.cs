using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <param name="Id">AppUserModelID jendela atau programnya; kosong bila tidak ada.</param>
/// <param name="Path">Berkas program; kosong bila Windows menolak menunjukkannya.</param>
public sealed record AppWindow(nint Handle, string Id, string Path, string Title, bool IsMinimized, string Monitor);

/// <summary>Jendela yang juga akan muncul di taskbar.</summary>
public sealed class AppWindows
{
    private readonly Dictionary<nint, (uint Process, string Id, string Path)> _known = [];

    public List<AppWindow> Read()
    {
        var found = new List<AppWindow>();
        var seen = new HashSet<nint>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsTaskbarWindow(hwnd)) return true;
            string title = Text(hwnd);
            if (title.Length == 0) return true;
            seen.Add(hwnd);
            GetWindowThreadProcessId(hwnd, out uint process);
            if (!_known.TryGetValue(hwnd, out var identity) || identity.Process != process) _known[hwnd] = identity = Identify(hwnd, process);
            found.Add(new(hwnd, identity.Id, identity.Path, title, IsIconic(hwnd), MonitorOf(hwnd)));
            return true;
        }, 0);
        foreach (nint gone in _known.Keys.Where(k => !seen.Contains(k)).ToList()) _known.Remove(gone);
        return found;
    }

    /// <summary>Jendela yang tampak di satu layar, yang terdepan lebih dulu.</summary>
    public static List<ScreenRect> VisibleOn(string monitor, int most)
    {
        var found = new List<ScreenRect>();
        EnumWindows((hwnd, _) =>
        {
            if (IsTaskbarWindow(hwnd) && !IsIconic(hwnd) && MonitorOf(hwnd) == monitor && Bounds(hwnd) is { Width: > 120, Height: > 120 } place) found.Add(place);
            return found.Count < most;
        }, 0);
        return found;
    }

    /// <summary>Aturan yang sama dengan taskbar: tampak, tidak dimiliki jendela lain, dan ada di desktop virtual ini.</summary>
    public static bool IsTaskbarWindow(nint hwnd)
    {
        if (!IsWindowVisible(hwnd)) return false;
        long style = GetWindowLongPtr(hwnd, -20);
        const long AppWindow = 0x40000, ToolWindow = 0x80, NoActivate = 0x08000000;
        if ((style & AppWindow) == 0 && ((style & (ToolWindow | NoActivate)) != 0 || GetWindow(hwnd, 4) != 0)) return false;
        return DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    /// <summary>Jendela teratas yang memiliki kotak dialog ini, atau jendela itu sendiri.</summary>
    public static nint OwnerOf(nint hwnd) => GetAncestor(hwnd, 3);

    public static void Activate(nint hwnd)
    {
        if (IsIconic(hwnd)) ShowWindowAsync(hwnd, 9);
        // Dialog yang sedang terbuka milik jendela ini yang harus maju, bukan jendela di belakangnya.
        nint popup = GetLastActivePopup(hwnd);
        SetForegroundWindow(popup != 0 && IsWindowVisible(popup) ? popup : hwnd);
    }

    public static void Minimize(nint hwnd) => ShowWindowAsync(hwnd, 6);
    public static void Maximize(nint hwnd) => ShowWindowAsync(hwnd, IsZoomed(hwnd) ? 9 : 3);
    public static bool IsMaximized(nint hwnd) => IsZoomed(hwnd);
    public static bool IsTopmost(nint hwnd) => (GetWindowLongPtr(hwnd, -20) & 8) != 0;
    public static void SetTopmost(nint hwnd, bool on) => SetWindowPos(hwnd, on ? -1 : -2, 0, 0, 0, 0, 0x4013); // tanpa memindahkan, mengubah ukuran, atau menunggu

    /// <summary>Menaruh jendela di separuh area kerja monitornya. Menunggu aplikasinya, jadi jangan dipanggil dari thread tampilan.</summary>
    public static void Snap(nint hwnd, bool left)
    {
        var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>(), Device = "" };
        if (IsHungAppWindow(hwnd) || !GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info)) return;
        if (IsZoomed(hwnd) || IsIconic(hwnd)) ShowWindow(hwnd, 9);
        // Bingkai yang tidak terlihat dihitung supaya jendelanya benar-benar rapat ke tepi.
        GetWindowRect(hwnd, out var outer);
        var seen = Bounds(hwnd);
        int half = (info.Work.Right - info.Work.Left) / 2, x = left ? info.Work.Left : info.Work.Left + half;
        int l = seen.Left - outer.Left, t = seen.Top - outer.Top, r = outer.Right - seen.Left - seen.Width, b = outer.Bottom - seen.Top - seen.Height;
        SetWindowPos(hwnd, 0, x - l, info.Work.Top - t, half + l + r, info.Work.Bottom - info.Work.Top + t + b, 0x4014);
    }

    public static bool IsMinimized(nint hwnd) => IsIconic(hwnd);
    public static bool Exists(nint hwnd) => IsWindow(hwnd);
    public static bool IsShown(nint hwnd) => IsWindowVisible(hwnd) && !IsIconic(hwnd);

    /// <summary>Mengembalikan fokus ke jendela yang tadi dipakai. Yang sudah ditutup, diperkecil, atau tersembunyi diganti jendela terdepan.</summary>
    public static void HandBack(nint before) => OverlayWindow.Activate(IsShown(before) ? before : Front());

    /// <summary>Jendela aplikasi lain yang paling depan; 0 bila semuanya diperkecil.</summary>
    private static nint Front()
    {
        nint found = 0;
        EnumWindows((hwnd, _) =>
        {
            if (IsIconic(hwnd) || !IsTaskbarWindow(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint process);
            if (process == Environment.ProcessId) return true;
            found = hwnd;
            return false;
        }, 0);
        return found;
    }

    /// <summary>Sama seperti menekan tombol silang: aplikasinya masih bisa bertanya soal pekerjaan yang belum disimpan.</summary>
    /// <returns>Salah bila Windows menolaknya, yaitu untuk aplikasi yang berjalan sebagai administrator.</returns>
    public static bool Close(nint hwnd) => PostMessage(hwnd, 0x112, 0xF060, 0) || !IsWindow(hwnd);

    /// <summary>Batas jendela yang terlihat mata, tanpa bingkai bayangannya.</summary>
    public static ScreenRect Bounds(nint hwnd)
    {
        if (DwmGetWindowAttribute(hwnd, 9, out RECT r, Marshal.SizeOf<RECT>()) != 0) GetWindowRect(hwnd, out r);
        return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    public static string TitleOf(nint hwnd) => Text(hwnd);

    /// <summary>Program dan identitas jendela aktif, misalnya untuk nama aplikasi di bar atas.</summary>
    public static (string Id, string Path) IdentityOf(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint process);
        var (_, id, path) = Identify(hwnd, process);
        return (id, path);
    }

    private static (uint, string, string) Identify(nint hwnd, uint process)
    {
        string id = WindowId(hwnd);
        // Aplikasi Store dibungkus jendela milik ApplicationFrameHost; programnya ada di jendela anaknya.
        if (ForegroundWatch.ClassOf(hwnd) == "ApplicationFrameWindow")
            for (nint child = FindWindowEx(hwnd, 0, "Windows.UI.Core.CoreWindow", null); child != 0; child = 0) GetWindowThreadProcessId(child, out process);
        nint handle = OpenProcess(0x1000, false, process);
        if (handle == 0) return (process, id, "");
        try
        {
            var text = new char[1024];
            int length = text.Length;
            string path = QueryFullProcessImageName(handle, 0, text, ref length) ? new(text, 0, length) : "";
            if (id.Length == 0)
            {
                length = text.Length;
                if (GetApplicationUserModelId(handle, ref length, text) == 0) id = new(text, 0, Math.Max(0, length - 1));
            }
            return (process, id, path);
        }
        finally { CloseHandle(handle); }
    }

    private static string WindowId(nint hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, in iid, out var store) != 0 || store is null) return "";
        var value = default(PROPVARIANT);
        try
        {
            var key = new PROPERTYKEY { Id = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Number = 5 };
            return store.GetValue(in key, out value) == 0 && value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "" : "";
        }
        finally
        {
            PropVariantClear(ref value);
            Marshal.ReleaseComObject(store);
        }
    }

    private static string Text(nint hwnd)
    {
        var text = new char[256];
        // Membaca judul yang disimpan Windows, tanpa menunggu aplikasinya menjawab.
        return new(text, 0, InternalGetWindowText(hwnd, text, text.Length));
    }

    private static string MonitorOf(nint hwnd)
    {
        var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>(), Device = "" };
        return GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info) ? info.Device : "";
    }

    private delegate bool WindowProc(nint hwnd, nint data);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct PROPERTYKEY { public Guid Id; public int Number; }
    [StructLayout(LayoutKind.Sequential)] private struct PROPVARIANT { public ushort Type; private readonly ushort _a, _b, _c; public nint Pointer; private readonly nint _d; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX { public int Size; public RECT Monitor, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(in PROPERTYKEY key, out PROPVARIANT value);
    }

    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint hwnd, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PROPVARIANT value);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowProc proc, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] private static extern nint GetLastActivePopup(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int InternalGetWindowText(nint hwnd, [Out] char[] text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string? type, string? title);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MONITORINFOEX info);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out RECT value, int size);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint process, uint flags, [Out] char[] name, ref int length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(nint process, ref int length, [Out] char[] id);
}

/// <summary>Pemberitahuan jendela dibuat, ditutup, diaktifkan, atau meminta perhatian; jalur yang sama dengan yang dipakai taskbar.</summary>
public static class ShellEvents
{
    public const int Created = 1, Destroyed = 2, Activated = 4, MinimizeTarget = 5, Redraw = 6, Replaced = 13, MonitorChanged = 16, FullscreenActivated = 0x8004, Flash = 0x8006;

    public static readonly int Message = RegisterWindowMessage("SHELLHOOK");

    public static bool Start(nint hwnd) => RegisterShellHookWindow(hwnd);
    public static void Stop(nint hwnd) => DeregisterShellHookWindow(hwnd);

    /// <summary>Jendela yang sedang diperkecil, dari pesan <see cref="MinimizeTarget"/>.</summary>
    public static nint Minimizing(nint info) => Marshal.ReadIntPtr(info);

    /// <summary>Memberi tahu Windows ke mana animasi mengecilnya terbang.</summary>
    /// <remarks>Dokumentasinya menulis RECT, tetapi yang dikirim Windows adalah empat angka 16-bit.</remarks>
    public static void Aim(nint info, ScreenRect place)
    {
        int[] edges = [place.Left, place.Top, place.Left + place.Width, place.Top + place.Height];
        for (int i = 0; i < edges.Length; i++) Marshal.WriteInt16(info, nint.Size + i * 2, (short)edges[i]);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(nint hwnd);
}
