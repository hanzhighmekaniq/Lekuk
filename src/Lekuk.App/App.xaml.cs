using System.Globalization;
using System.Windows;
using Lekuk.Core;

namespace Lekuk.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _showSignal, _quitSignal;
    private RegisteredWaitHandle? _showWait, _quitWait;
    private TrayIcon? _tray;
    private AppServices? _services;
    private SettingsWindow? _settingsWindow;
    private NotchWindow? _notch;
    private IntroWindow? _intro;
    private TourWindow? _tour;
    private LanguageInfo? _language;
    private bool _stopping;
    private Widgets.WidgetHost? _widgets;
    private StandbyService? _standby;
    private Docking.DockHost? _dock;
    private Docking.BarHost? _bar;
    private Docking.StartHost? _start;
    private Docking.StageHost? _stage;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // --measure <folder>: ukur FPS dan CPU. --fps <folder>: FPS saja. --snapshot <folder>: gambar tiap tampilan.
        if (e.Args is ["--measure" or "--measure-ui" or "--fps" or "--snapshot", var folder])
        {
            _ = Diagnostics.RunAsync(folder, e.Args[0]);
            return;
        }

        if (e.Args is [Program.Restarted, var before, ..] && int.TryParse(before, out int old))
            try { System.Diagnostics.Process.GetProcessById(old).WaitForExit(15_000); } catch (ArgumentException) { } // sudah selesai

        string instance = Program.InstanceName(Program.CustomFolder);

        _mutex = new Mutex(true, instance, out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, instance + ".Show");
        _quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, instance + Cleanup.QuitSignal);
        if (!first)
        {
            if (e.Args is not [Program.StartedByWindows]) _showSignal.Set();
            Shutdown();
            return;
        }

        _quitWait = ThreadPool.RegisterWaitForSingleObject(_quitSignal, (_, _) => Dispatcher.BeginInvoke(Quit), null, Timeout.Infinite, true);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.BeginInvoke(Reveal), null, Timeout.Infinite, false);
        string data = Program.CustomFolder ?? AppServices.DefaultFolder;
        if (Program.CustomFolder is null) SettingsWindow.KeepStartsWithWindows();
        new ErrorLog(data).Watch(this, () => { if (!_stopping) Restart(null); });
        Lekuk.Core.Daily.Backups.Apply(data); // cadangan yang dipilih pengguna sebelum memulai ulang
        _services = CreateServices(data, e.Args is [Program.InLanguage, var code] ? code : null);
        // Pemasangan baru: bahasa dan tampilan dipilih dulu, baru notch-nya muncul.
        if (_services.Settings.IsNew && e.Args is not [Program.StartedByWindows]) ShowIntro(true, () => Begin(e.Args, true));
        else Begin(e.Args, false);
    }

    private void Begin(string[] args, bool introduced)
    {
        _language = L.Current;
        Ui.Guard.QuitRequested = Quit;
        _services!.SettingsRequested += OpenSettings;
        var window = _notch = new NotchWindow(_services);
        window.Show();
        _ = new FloatingLyrics(_services);
        _widgets = new(_services);
        _standby = new(_services) { IsBusy = () => _services.Prompter.IsRunning || Windows.OfType<CaptureOverlay>().Any() };
        _services.ShowStandby = _standby.Show;
        _services.Restart = Restart;
        _services.ShowTour = ShowTour;
        // Bahasa yang diganti di tengah jalan baru rata di semua jendela setelah dimulai ulang.
        _services.ShowIntro = () => ShowIntro(false, () => { if (L.Current != _language) Restart(null); });
        _dock = new(_services);
        _bar = new(_services, _dock);
        _start = new(_services, _dock);
        _stage = new(_services, _dock);
        _services.StartClock();
        _services.Start();
        _tray = new TrayIcon(window, _services, Quit);

        var s = _services.Settings.Current;
        if (introduced) ShowTour();
        else if (args is [Program.Restarted, _, var section]) OpenSettings(section);
        else if (s.KeepOpen) window.Reveal();
        else if (s.Greeting) window.Greet(T("Halo"));
        if (Program.CustomFolder is not null) { _services.Updates.TryTest(); return; }
        _services.Updates.Start();
        if (FanSetup.ShouldInvite(_services)) InviteFans();
    }

    // Menunggu saat yang tenang: tur sudah selesai dan pengguna tidak sedang layar penuh.
    private void InviteFans()
    {
        var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        wait.Tick += (_, _) =>
        {
            if (_tour is not null || _intro is not null || _notch is not { IsVisible: true } || _services!.IsFullscreen || _services.Alerts.IsQuiet) return;
            wait.Stop();
            if (FanSetup.ShouldInvite(_services)) FanSetup.Invite(_services);
        };
        wait.Start();
    }

    private void Quit()
    {
        _stopping = true;
        Shutdown();
    }

    // Lekuk dibuka lagi padahal sudah berjalan.
    private void Reveal()
    {
        if (_intro is not null) _intro.Activate(); else _notch?.Reveal(false);
    }

    private async void ShowTour()
    {
        await Task.Delay(700); // jendela sebelumnya menutup dulu, dan notch sudah di tempatnya
        if (_notch is not { IsVisible: true } || _tour is not null) return;
        _tour = new TourWindow(_notch, _services!.Settings.Current);
        _tour.Closed += (_, _) => _tour = null;
        _tour.Begin();
    }

    private void ShowIntro(bool first, Action then)
    {
        if (_intro is not null) { _intro.Activate(); return; }
        _intro = new IntroWindow(_services!, first);
        _intro.Closed += (_, _) =>
        {
            _intro = null;
            if (!_stopping) then();
        };
        _intro.Show();
        _intro.Activate();
    }

    private void Restart(string? section)
    {
        var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { Program.Restarted, Environment.ProcessId.ToString(CultureInfo.InvariantCulture) } };
        if (section is not null) start.ArgumentList.Add(section);
        System.Diagnostics.Process.Start(start)?.Dispose();
        Quit();
    }

    /// <param name="language">Kode bahasa untuk pemasangan baru; pilihan yang sudah tersimpan tidak diubah.</param>
    public static AppServices CreateServices(string folder, string? language = null)
    {
        var services = new AppServices(folder);
        if (services.Settings.IsNew)
            services.Settings.Update(s =>
            {
                HomeCountry.Apply(s, Lekuk.Windows.WindowsUser.Country());
                if (L.Available.FirstOrDefault(l => l.Code == language) is { } chosen) s.Language = chosen.Id;
            });
        L.Use(services.Settings.Current.Language, CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        ApplyClock();
        services.Settings.Changed += ApplyClock; // bahasa baru berlaku setelah Lekuk dimulai ulang, format jam langsung

        void ApplyClock() => L.UseClock(services.Settings.Current.Clock, CultureInfo.CurrentCulture);

        return services;
    }

    private void OpenSettings(string? section)
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_services!);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized)
            _settingsWindow.WindowState = WindowState.Normal;
        if (section is not null) _settingsWindow.Select(section);
        _settingsWindow.Activate();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _stopping = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _quitWait?.Unregister(null);
        _tray?.Dispose();
        _stage?.Dispose();
        _start?.Dispose();
        _bar?.Dispose();
        _dock?.Dispose();
        _standby?.Dispose();
        _widgets?.Dispose();
        _services?.Dispose();
        _showSignal?.Dispose();
        _quitSignal?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
        Lekuk.Windows.ProcessExit.Now(e.ApplicationExitCode);
    }
}
