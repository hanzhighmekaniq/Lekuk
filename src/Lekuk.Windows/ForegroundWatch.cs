using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Memberi tahu saat pengguna berpindah jendela. Hanya bekerja saat ada perpindahan, bukan memantau terus.</summary>
public sealed class ForegroundWatch : IDisposable
{
    private const uint Foreground = 0x0003, MinimizeEnd = 0x0017;
    private readonly WinEventProc _callback; // dipegang supaya tidak dibuang selama Windows memakainya
    private readonly nint _hook;

    public ForegroundWatch()
    {
        _callback = (_, _, hwnd, _, _, _, _) => Changed?.Invoke(hwnd);
        _hook = SetWinEventHook(Foreground, Foreground, 0, _callback, 0, 0, 0);
    }

    public event Action<nint>? Changed;

    public static string ClassOf(nint hwnd)
    {
        var name = new char[128];
        return new string(name, 0, GetClassName(hwnd, name, name.Length));
    }

    /// <summary>
    /// Pengguna masih di desktop: yang aktif desktopnya sendiri, atau panel Lekuk yang selalu di atas seperti Pusat Kontrol.
    /// Panel seperti itu terbuka di depan desktop tanpa menurunkannya.
    /// </summary>
    public static bool IsOnDesktop(nint front) => ClassOf(front) is "Progman" or "WorkerW"
        || front != 0 && AppWindows.IsTopmost(front) && GetWindowThreadProcessId(front, out uint process) != 0 && process == Environment.ProcessId;

    /// <summary>Desktop sedang berada di depan jendela ini, misalnya setelah Win+D.</summary>
    public static bool IsBehindDesktop(nint window)
    {
        nint hwnd = GetTopWindow(0);
        for (int i = 0; hwnd != 0 && i < 2000; i++, hwnd = GetWindow(hwnd, 2))
        {
            if (hwnd == window) return false;
            if (IsWindowVisible(hwnd) && ClassOf(hwnd) is "Progman" or "WorkerW" && GetWindowRect(hwnd, out var r) && r.Right - r.Left > 400) return true;
        }
        return false;
    }

    public void Dispose() => UnhookWinEvent(_hook);

    private delegate void WinEventProc(nint hook, uint ev, nint hwnd, int obj, int child, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, [Out] char[] name, int max);
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
}
