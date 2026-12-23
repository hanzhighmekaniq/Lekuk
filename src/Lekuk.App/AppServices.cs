using System.IO;
using System.Net.Http;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App;

/// <summary>Semua layanan aplikasi. Tampilan hanya membaca dari sini.</summary>
public sealed class AppServices : IDisposable
{
    private readonly DispatcherTimer _timer = new();

    public AppServices(string folder)
    {
        Folder = folder;
        Settings = new(Path.Combine(folder, "pengaturan.json"));
        Theme.Apply(Settings.Current);
        Settings.Changed += () => Theme.Apply(Settings.Current); // harus pelanggan pertama
        Ai = new(folder);
        Media = new(Settings, Http, folder);
        _timer.Tick += (_, _) => { Schedule(); OnTick(); };
    }

    public string Folder { get; }
    public HttpClient Http { get; } = CreateHttp();
    public SettingsService Settings { get; }
    public AiMonitor Ai { get; }
    public MediaService Media { get; }
    public SystemStats Stats { get; } = new();

    /// <summary>Tepat setiap pergantian detik.</summary>
    public event Action? Tick;
    public event Action? SettingsRequested;
    public event Action? ThemeChanged;
    public event Action? FullscreenChanged;

    /// <summary>Aplikasi lain sedang memakai layar penuh di monitor utama.</summary>
    public bool IsFullscreen { get; private set; }

    public void StartClock()
    {
        Stats.Sample();
        Schedule();
        _timer.Start();
        SystemEvents.UserPreferenceChanged += OnPreference;
    }

    public void Start()
    {
        Ai.Start();
        Media.Start();
    }

    public void OpenSettings() => SettingsRequested?.Invoke();

    private void Schedule() => _timer.Interval = TimeSpan.FromMilliseconds(1005 - DateTime.Now.Millisecond);

    private void OnTick()
    {
        Stats.Sample();
        bool fullscreen = DisplayInfo.IsFullscreenAppActive(DisplayInfo.Primary());
        if (fullscreen != IsFullscreen)
        {
            IsFullscreen = fullscreen;
            FullscreenChanged?.Invoke();
        }
        Tick?.Invoke();
    }

    private void OnPreference(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;
        _timer.Dispatcher.BeginInvoke(() =>
        {
            Theme.Apply(Settings.Current);
            ThemeChanged?.Invoke();
        });
    }

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("desktop-notch/1.0");
        return http;
    }

    public void Dispose()
    {
        _timer.Stop();
        SystemEvents.UserPreferenceChanged -= OnPreference;
        Ai.Dispose();
        Media.Dispose();
        Settings.Flush();
        Http.Dispose();
    }
}
