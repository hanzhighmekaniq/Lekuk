using System.IO;
using System.Windows;

namespace Lekuk.App;

public partial class App : Application
{
    private const string InstanceName = @"Local\Lekuk.Instance";
    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private TrayIcon? _tray;
    private SettingsService? _settings;
    private SettingsWindow? _settingsWindow;
    private AiMonitor? _ai;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // --measure <folder>: ukur FPS dan CPU. --fps <folder>: FPS otomatis saja. --snapshot <folder>: simpan gambar tiap tampilan.
        if (e.Args is ["--measure" or "--fps" or "--snapshot", var folder])
        {
            var testSettings = new SettingsService(Path.Combine(folder, "pengaturan.json"));
            var testAi = new AiMonitor(folder);
            var probe = new NotchWindow(testSettings, testAi);
            probe.Show();
            _ = Diagnostics.RunAsync(probe, testSettings, testAi, folder, e.Args[0]);
            return;
        }

        _mutex = new Mutex(true, InstanceName, out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        if (!first)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }

        // LEKUK_DATA memindahkan folder data, misalnya untuk pengujian.
        string data = Environment.GetEnvironmentVariable("LEKUK_DATA") is { Length: > 0 } custom ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lekuk");
        _settings = new SettingsService(Path.Combine(data, "pengaturan.json"));
        _ai = new AiMonitor(data);
        var window = new NotchWindow(_settings, _ai);
        window.SettingsRequested += OpenSettings;
        window.Show();
        _ai.Start();
        _tray = new TrayIcon(window, _settings, OpenSettings, Shutdown);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal,
            (_, _) => Dispatcher.BeginInvoke(window.Reveal), null, Timeout.Infinite, false);
    }

    private void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settings!, _ai!);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized)
            _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _ai?.Dispose();
        _settings?.Flush();
        _showWait?.Unregister(null);
        _tray?.Dispose();
        _showSignal?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
