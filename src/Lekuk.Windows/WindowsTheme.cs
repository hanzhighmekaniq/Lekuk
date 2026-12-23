using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Lekuk.Windows;

public static class WindowsTheme
{
    private const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>Mengganti mode terang atau gelap Windows, sama seperti di Pengaturan Windows.</summary>
    public static void SetLight(bool light)
    {
        Registry.SetValue(Personalize, "AppsUseLightTheme", light ? 1 : 0, RegistryValueKind.DWord);
        Registry.SetValue(Personalize, "SystemUsesLightTheme", light ? 1 : 0, RegistryValueKind.DWord);
        SendMessageTimeout(0xFFFF, 0x001A, 0, "ImmersiveColorSet", 2, 200, out _);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeout(nint hwnd, uint message, nint w, string l, uint flags, uint timeout, out nint result);

    public static bool AppsUseLight() => Registry.GetValue(Personalize, "AppsUseLightTheme", 0) is 1;
    /// <summary>Taskbar dan ikon di dekat jam memakai latar terang.</summary>
    public static bool TaskbarIsLight() => Registry.GetValue(Personalize, "SystemUsesLightTheme", 0) is 1;
}
