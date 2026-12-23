using System.Windows.Automation;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Uji coba: membuka panel ikon tersembunyi milik Windows, juga saat taskbar disembunyikan.</summary>
public static class TrayIcons
{
    public static async void Open(AppServices app)
    {
        if (await Task.Run(TryOpen)) return;
        app.Alerts.Show(new(T("Ikon tersembunyi tidak bisa dibuka"), T("Windows tidak menampilkan panelnya. Tampilkan taskbar sebentar dari Pengaturan Dock."), "\uE7BA") { Logged = false });
    }

    private static bool TryOpen()
    {
        try
        {
            foreach (nint taskbar in Taskbar.Windows())
            {
                var root = AutomationElement.FromHandle(taskbar);
                // Tombolnya tidak punya nama tetap antar bahasa, tetapi id-nya sama.
                var button = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon")).Cast<AutomationElement>()
                    .FirstOrDefault(e => e.Current.ClassName == "SystemTray.NormalButton");
                if (button is null) continue;
                if (button.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke)) { ((InvokePattern)invoke).Invoke(); return true; }
                if (button.TryGetCurrentPattern(TogglePattern.Pattern, out object toggle)) { ((TogglePattern)toggle).Toggle(); return true; }
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or System.Runtime.InteropServices.COMException or InvalidOperationException or TimeoutException) { } // Explorer sedang sibuk
        return false;
    }
}
