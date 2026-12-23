using System.Windows;
using System.Windows.Interop;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>Menjaga jendela yang harus terus ada selama Lekuk berjalan: notch, Dock, bar, dan widget.</summary>
public static class Guard
{
    private const int WmClose = 0x0010, MouseActivate = 0x0021, SysCommand = 0x0112, ScClose = 0xF060, NoActivate = 3;
    private static readonly HashSet<nint> Kept = [];

    /// <summary>Program lain meminta jendela itu ditutup, misalnya taskkill atau Task Manager. Yang dimaksud adalah seluruh Lekuk.</summary>
    public static Action? QuitRequested { get; set; }

    /// <summary>
    /// Alt+F4 hampir selalu ditujukan ke aplikasi lain, jadi tidak boleh menutup jendela ini. Menutup lewat kode tetap bisa.
    /// </summary>
    /// <param name="instead">Yang dilakukan saat Alt+F4 ditekan di sini.</param>
    public static void Keep(Window window, Action? instead = null)
    {
        nint hwnd = new WindowInteropHelper(window).EnsureHandle();
        // Hanya pesan dari luar yang lewat antrean; Window.Close mengirimnya langsung.
        if (Kept.Count == 0) ComponentDispatcher.ThreadFilterMessage += OnMessage;
        Kept.Add(hwnd);
        window.Closed += (_, _) =>
        {
            Kept.Remove(hwnd);
            if (Kept.Count == 0) ComponentDispatcher.ThreadFilterMessage -= OnMessage;
        };
        HwndSource.FromHwnd(hwnd)!.AddHook((nint _, int message, nint w, nint _, ref bool handled) =>
        {
            // Jendela tanpa fokus tetap merebut fokus dari jendela Lekuk yang lain, misalnya Menu Mulai, kecuali ditolak di sini.
            if (message == MouseActivate && !OverlayWindow.IsActivatable(hwnd)) { handled = true; return NoActivate; }
            if (message != SysCommand || ((int)w & 0xFFF0) != ScClose) return 0;
            handled = true;
            instead?.Invoke();
            return 0;
        });
    }

    private static void OnMessage(ref MSG message, ref bool handled)
    {
        if (message.message != WmClose || !Kept.Contains(message.hwnd)) return;
        handled = true;
        QuitRequested?.Invoke();
    }
}
