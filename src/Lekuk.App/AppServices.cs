using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;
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
        // Data uji di folder lain tidak boleh menyentuh rahasia milik pengguna.
        Secrets = new(ScopeOf(folder));
        Ui.Motion.Follow(this);
        Settings = new(Path.Combine(folder, "pengaturan.json"));
        Theme.Apply(Settings.Current);
        Settings.Changed += () => Theme.Apply(Settings.Current); // harus pelanggan pertama
        Ai = new(folder);
        Media = new(Settings, Http, folder);
        Alerts = new(Settings);
        Timers = new(Settings, Alerts, folder);
        Shelf = new(Settings, folder);
        Apps = new();
        string data = Path.Combine(folder, "data.db");
        Data = new(data, () => Backups.Rescue(data, Settings.Current.BackupFolder, Backups.DefaultFolder(folder)));
        Data.Failed += OnDataFailed;
        Backup = new(this);
        Tasks = new(Settings, Alerts, Data);
        Notes = new(Data);
        Battery = new(Data);
        Water = new(Settings, Alerts, Data);
        Reminders = new(Alerts, folder);
        Weather = new(Settings, Http, folder);
        Follower = new(Settings);
        Prayer = new(Settings, Alerts, Media);
        Money = new(Data);
        Calendar = new(Settings, Alerts, Http, Secrets, folder);
        System = new();
        Hud = new(Settings, System, Alerts, Media);
        Input = new(Settings) { IsFullscreen = DisplayInfo.IsForegroundFullscreen };
        Notices = new(Settings, Alerts);
        Capture = new(Settings, Alerts, Shelf) { Translate = text => Translate(text) };
        Chat = new(Settings, Secrets, Alerts, folder == DefaultFolder ? null : Environment.GetEnvironmentVariable("LEKUK_AI")) { OpenPage = () => OpenPage(NotchPage.Chat) };
        Rates = new(Settings, Http, folder);
        Passwords = new(Settings);
        Search = new(this);
        Wallpaper = new(Settings, folder);
        Prompter = new(Shelf, folder);
        Alerts.IsHeldBack = () => Prompter.IsRunning;
        Preview = new(this);
        Updates = new(this);
        _timer.Tick += (_, _) => { Schedule(); OnTick(); };
    }

    public static string DefaultFolder => Program.DefaultFolder;
    public static string ScopeOf(string folder) => folder == DefaultFolder ? "Lekuk" : "Lekuk-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder)))[..12];
    public string Folder { get; }
    public Secrets Secrets { get; }
    public HttpClient Http { get; } = CreateHttp();
    public SettingsService Settings { get; }
    public AiMonitor Ai { get; }
    public MediaService Media { get; }
    public AlertService Alerts { get; }
    public TimerService Timers { get; }
    public ShelfService Shelf { get; }
    public AppsService Apps { get; }
    public Store Data { get; }
    public BackupService Backup { get; }
    public TaskService Tasks { get; }
    public WaterService Water { get; }
    public NoteService Notes { get; }
    public BatteryService Battery { get; }
    public ForegroundWatch Foreground { get; } = new();
    public ReminderService Reminders { get; }
    public WeatherService Weather { get; }
    public PlaceFollower Follower { get; }
    public PrayerService Prayer { get; }
    public MoneyService Money { get; }
    public CalendarService Calendar { get; }
    public SystemService System { get; }
    public HudService Hud { get; }
    public InputService Input { get; }
    public NotificationService Notices { get; }
    public CaptureService Capture { get; }
    public SearchService Search { get; }
    public ChatService Chat { get; }
    public WallpaperService Wallpaper { get; }
    public PrompterService Prompter { get; }
    public PreviewService Preview { get; }
    public UpdateService Updates { get; }
    public RateService Rates { get; }
    public PasswordWatch Passwords { get; }
    /// <summary>Wallpaper buram untuk notch, Dock, dan bar atas.</summary>
    public Docking.Glass Glass { get; } = new();
    public SystemStats Stats { get; } = new();

    /// <summary>Menempel clipboard ke aplikasi yang dipakai pengguna sebelum menyentuh notch.</summary>
    public Action PasteIntoPrevious { get; set; } = () => { };

    internal Func<string?> StartOnTop { get; set; } = () => null;
    internal Func<bool> KeepTopBar { get; set; } = () => false;
    internal Action<bool> HideIdleNotch { get; set; } = _ => { };
    public Action CloseNotch { get; set; } = () => { };
    /// <summary>Menahan notch tetap terbuka selama halamannya dipakai tanpa mouse, misalnya saat prompter berjalan.</summary>
    public Action<bool> HoldNotch { get; set; } = _ => { };
    /// <summary>FPS animasi yang berlaku sekarang.</summary>
    public Func<int> AnimationFps { get; set; } = () => 60;
    public Action ShowStandby { get; set; } = () => { };
    /// <summary>Pilihan awal langkah demi langkah.</summary>
    public Action ShowIntro { get; set; } = () => { };
    /// <summary>Penunjuk singkat di sekitar notch.</summary>
    public Action ShowTour { get; set; } = () => { };
    /// <summary>Menutup lalu menjalankan Lekuk lagi; isinya bagian pengaturan yang dibuka sesudahnya.</summary>
    public Action<string?> Restart { get; set; } = _ => { };
    /// <summary>Membuka atau menutup Menu Mulai milik Lekuk; null berarti di layar tempat mouse berada.</summary>
    public Action<Docking.StartAnchor?> ToggleStart { get; set; } = _ => { };
    public Func<nint> NotchHandle { get; set; } = () => 0;
    public Action<NotchPage> OpenPage { get; set; } = _ => { };
    /// <summary>Membuka halaman terjemahan dengan teks ini.</summary>
    public Action<string> Translate { get; set; } = _ => { };

    /// <summary>Memindahkan ketikan ke kolom di halaman notch.</summary>
    public Action<global::System.Windows.Controls.Control> FocusField { get; set; } = _ => { };

    /// <summary>Tepat setiap pergantian detik.</summary>
    public event Action? Tick;
    /// <summary>Isinya judul bagian yang diminta, atau null.</summary>
    public event Action<string?>? SettingsRequested;
    public event Action? ThemeChanged;
    public event Action? FullscreenChanged;

    /// <summary>Aplikasi lain sedang memakai layar penuh di layar tempat notch berada.</summary>
    public bool IsFullscreen { get; private set; }
    /// <summary>Aplikasi layar penuh itu peramban, misalnya sedang memutar video.</summary>
    public bool IsFullscreenBrowser { get; private set; }

    /// <summary>Layar tempat notch berada.</summary>
    public MonitorBounds NotchMonitor => DisplayInfo.Named(Settings.Current.NotchMonitor);

    public bool IsFullscreenOn(MonitorBounds monitor) => monitor.Device == _notchDevice ? IsFullscreen : DisplayInfo.FullscreenWindow(monitor) != 0;
    private string _notchDevice = "";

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
        Shelf.Start();
        System.Start();
        Input.Start();
        Passwords.Follow();
        TellAboutData();
    }

    private void TellAboutData()
    {
        if (Data.IsTemporary) Alerts.Show(new(T("Data HanzDeck tidak bisa dibuka"), T("Mungkin sedang dipakai program lain atau disknya penuh. Catatan dan tugas baru hilang saat HanzDeck ditutup. Coba mulai ulang."), "\uE783")
            { Warn = true, Persistent = true, Actions = [new(T("Mulai ulang HanzDeck"), () => Restart(null))] });
        else if (Data.IsRescued) Alerts.Show(new(T("Data dipulihkan dari cadangan"), T("Data yang rusak disimpan sebagai data.db.rusak. Perubahan setelah cadangan terakhir mungkin tidak ada."), "\uE777") { Persistent = true });
        else if (Data.IsReset) Alerts.Show(new(T("Data HanzDeck rusak"), T("Belum ada cadangan, jadi dimulai dari kosong. Data yang rusak disimpan sebagai data.db.rusak."), "\uE783") { Warn = true, Persistent = true });
    }

    private DateTime _toldFailure;

    private void OnDataFailed()
    {
        if (DateTime.Now - _toldFailure < TimeSpan.FromMinutes(30) && DateTime.Now >= _toldFailure) return;
        _toldFailure = DateTime.Now;
        _timer.Dispatcher.BeginInvoke(() => Alerts.Show(new(T("Perubahan tidak tersimpan"), T("Disknya mungkin penuh, atau datanya sedang dipakai program lain."), "\uE783") { Warn = true, Persistent = true }));
    }

    /// <summary>Data yang sesaat tidak bisa ditulis tidak boleh menghentikan yang lain; pengguna sudah diberi tahu lewat <see cref="Store.Failed"/>.</summary>
    private static void Guarded(Action step)
    {
        try { step(); }
        catch (Microsoft.Data.Sqlite.SqliteException) { }
    }

    public void OpenSettings(string? section = null) => SettingsRequested?.Invoke(section);

    /// <summary>Windows tidak mengizinkan aplikasi biasa memerintah aplikasi yang berjalan sebagai administrator; pengguna diberi tahu alasannya.</summary>
    public bool Obeyed(bool obeyed)
    {
        if (!obeyed) Hud.Show(new("\uE72E", T("Aplikasi ini berjalan sebagai administrator"), Warn: true));
        return obeyed;
    }

    public bool CloseWindows(params AppWindow[] windows) => Obeyed(windows.Aggregate(true, (all, w) => AppWindows.Close(w.Handle) && all));

    private void Schedule() => _timer.Interval = TimeSpan.FromMilliseconds(1005 - DateTime.Now.Millisecond);

    private void OnTick()
    {
        Stats.Sample();
        var monitor = NotchMonitor;
        _notchDevice = monitor.Device;
        nint covering = DisplayInfo.FullscreenWindow(monitor);
        bool fullscreen = covering != 0, browser = fullscreen && NotchRules.IsBrowser(AppWindows.IdentityOf(covering).Path);
        if (fullscreen != IsFullscreen || browser != IsFullscreenBrowser)
        {
            (IsFullscreen, IsFullscreenBrowser) = (fullscreen, browser);
            FullscreenChanged?.Invoke();
        }
        Timers.Tick();
        var now = DateTime.Now;
        Guarded(() => Tasks.Tick(now));
        Guarded(() => Water.Tick(now));
        Reminders.Tick(now);
        Calendar.Tick(now);
        Hud.Tick(Stats.Power);
        Notices.Tick(now);
        Follower.Tick(now);
        Prayer.Tick(DateTimeOffset.Now);
        Guarded(() => Battery.Tick(now, Stats.Power.Percent, Stats.Power.PluggedIn));
        Wallpaper.Tick(now);
        Backup.Tick(now);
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
        Shelf.Dispose();
        Input.Dispose();
        Passwords.Dispose();
        Glass.Dispose();
        Chat.Dispose();
        Foreground.Dispose();
        Prompter.Dispose();
        System.Dispose();
        Prayer.StopSound();
        Settings.Flush();
        Data.Dispose();
        Http.Dispose();
    }
}
