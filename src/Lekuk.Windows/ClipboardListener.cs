using System.Runtime.InteropServices;

namespace Lekuk.Windows;

public static class ClipboardListener
{
    public const int Message = 0x031D; // WM_CLIPBOARDUPDATE

    /// <summary>Penanda resmi yang dipasang pengelola kata sandi agar isinya tidak dicatat.</summary>
    public static readonly string[] SecretFormats = ["ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore"];
    /// <summary>Berisi 0 bila isi tidak boleh masuk riwayat.</summary>
    public const string HistoryFormat = "CanIncludeInClipboardHistory";

    public static bool Add(nint hwnd) => AddClipboardFormatListener(hwnd);
    public static void Remove(nint hwnd) => RemoveClipboardFormatListener(hwnd);

    [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(nint hwnd);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(nint hwnd);
}
