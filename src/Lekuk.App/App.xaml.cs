using System.Windows;

namespace Lekuk.App;

public partial class App : Application
{
    private const string InstanceName = @"Local\Lekuk.Instance";
    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Lekuk.exe --measure <folder>: ukur FPS, simpan gambar notch, lalu keluar.
        if (e.Args is ["--measure", var folder])
        {
            var probe = new NotchWindow();
            probe.Show();
            _ = Diagnostics.RunAsync(probe, folder);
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

        var window = new NotchWindow();
        window.Show();
        _tray = new TrayIcon(window, Shutdown);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal,
            (_, _) => Dispatcher.BeginInvoke(window.Reveal), null, Timeout.Infinite, false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _tray?.Dispose();
        _showSignal?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
