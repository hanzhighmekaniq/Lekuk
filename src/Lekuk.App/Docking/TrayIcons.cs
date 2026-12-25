using System.Runtime.InteropServices;
using System.Windows.Automation;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Membuka panel ikon tersembunyi milik Windows di dekat ikon yang diklik, juga saat taskbar disembunyikan.</summary>
public static class TrayIcons
{
    /// <param name="icon">Letak ikon yang diklik di layar, dalam piksel.</param>
    public static async void Open(AppServices app, TaskbarHider taskbar, ScreenRect icon, bool above)
    {
        bool animate = Ui.Motion.IsOn && !above;
        if (await Task.Run(() => taskbar.Reach(() => TryOpen(icon, above, animate)))) return;
        app.Alerts.Show(new(T("Ikon tersembunyi tidak bisa dibuka"), T("Windows tidak menampilkan panelnya. Tampilkan taskbar sebentar dari Pengaturan Dock."), "\uE7BA") { Logged = false });
    }

    private static bool TryOpen(ScreenRect icon, bool above, bool animate)
    {
        bool open = TrayPanel.IsOpen;
        // Taskbar yang baru dimunculkan perlu waktu untuk mengisi dirinya.
        for (long end = Environment.TickCount64 + 1800; Environment.TickCount64 < end; Thread.Sleep(30))
        {
            if (!Press()) continue;
            if (open) return true; // klik kedua menutupnya
            if (!TrayPanel.WaitOpen(900)) return false;
            TrayPanel.MoveBeside(icon, above, animate);
            return true;
        }
        return false;
    }

    private static bool Press()
    {
        try
        {
            foreach (nint taskbar in Taskbar.Windows())
            {
                // Tombolnya tidak punya nama tetap antar bahasa, tetapi id-nya sama.
                var button = AutomationElement.FromHandle(taskbar).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon")).Cast<AutomationElement>()
                    .FirstOrDefault(e => e.Current.ClassName == "SystemTray.NormalButton");
                if (button is null) continue;
                if (button.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke)) { ((InvokePattern)invoke).Invoke(); return true; }
                if (button.TryGetCurrentPattern(TogglePattern.Pattern, out object toggle)) { ((TogglePattern)toggle).Toggle(); return true; }
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException) { } // Explorer sedang sibuk
        return false;
    }
}
