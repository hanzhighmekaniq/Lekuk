using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Lekuk.Core;

namespace Lekuk.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private TrayIcon? _tray;
    private AppServices? _services;
    private SettingsWindow? _settingsWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // --measure <folder>: ukur FPS dan CPU. --fps <folder>: FPS saja. --snapshot <folder>: gambar tiap tampilan.
        if (e.Args is ["--measure" or "--fps" or "--snapshot", var folder])
        {
            _ = Diagnostics.RunAsync(folder, e.Args[0]);
            return;
        }

        // LEKUK_DATA memindahkan folder data, misalnya untuk pengujian, dan membuat instance terpisah.
        string? custom = Environment.GetEnvironmentVariable("LEKUK_DATA");
        string data = custom is { Length: > 0 } ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lekuk");
        string instance = @"Local\Lekuk.Instance" + (custom is { Length: > 0 }
            ? "." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(custom)))[..16] : "");

        _mutex = new Mutex(true, instance, out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, instance + ".Show");
        if (!first)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }

        _services = CreateServices(data);
        _services.SettingsRequested += OpenSettings;
        var window = new NotchWindow(_services);
        window.Show();
        _ = new FloatingLyrics(_services);
        _services.StartClock();
        _services.Start();
        _tray = new TrayIcon(window, _services, Shutdown);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal,
            (_, _) => Dispatcher.BeginInvoke(window.Reveal), null, Timeout.Infinite, false);
    }

    public static AppServices CreateServices(string folder)
    {
        var services = new AppServices(folder);
        L.Use(services.Settings.Current.Language, CultureInfo.CurrentUICulture);
        return services;
    }

    private void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_services!);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized)
            _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _tray?.Dispose();
        _services?.Dispose();
        _showSignal?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
