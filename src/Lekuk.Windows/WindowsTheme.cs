using Microsoft.Win32;

namespace Lekuk.Windows;

public static class WindowsTheme
{
    public static bool AppsUseLight() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 0) is 1;
}
