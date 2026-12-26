using System.Windows.Interop;
using System.Windows.Threading;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <param name="Windows">Jendela terdepan lebih dulu.</param>
public sealed record RunningApp(KnownApp App, AppWindow[] Windows);

/// <summary>Aplikasi yang sedang berjalan, dikelompokkan seperti di taskbar. Hanya bekerja saat Windows memberi tahu ada perubahan.</summary>
public sealed class RunningApps : IDisposable
{
    private readonly AppServices _app;
    private readonly AppWindows _windows = new();
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly HashSet<nint> _flashing = [];
    private List<RunningApp> _apps = [];
    private HwndSource? _source;
    private int _users;
    private DateTime _matchedAt;

    public RunningApps(AppServices app)
    {
        _app = app;
        _settle.Tick += (_, _) => { _settle.Stop(); Read(); };
    }

    public IReadOnlyList<RunningApp> Apps => _apps;
    public AppMatch Match { get; private set; } = new([]);

    /// <summary>Jendela aplikasi yang sedang dipakai; 0 saat desktop yang aktif. Panel milik Lekuk sendiri tidak dihitung.</summary>
    /// <remarks>
    /// Yang diperkecil tidak pernah dihitung aktif. Setelah diperkecil, fokus bisa jatuh ke taskbar yang disembunyikan atau tidak ke mana-mana,
    /// jadi tidak ada kabar jendela penggantinya; tanpa ini klik berikutnya di Dock memperkecilnya lagi, bukan membukanya.
    /// </remarks>
    public nint Active { get => field != 0 && AppWindows.IsMinimized(field) ? 0 : field; private set; }

    /// <summary>Letak ikon sebuah jendela di layar, tujuan animasi saat jendelanya diperkecil.</summary>
    public Func<nint, ScreenRect?>? IconOf { get; set; }

    public event Action? Changed;

    public bool IsFlashing(RunningApp app) => app.Windows.Any(w => _flashing.Contains(w.Handle));
    public RunningApp? Of(nint window)
    {
        foreach (var app in _apps)
            foreach (var item in app.Windows)
                if (item.Handle == window) return app;
        return null;
    }

    /// <summary>Mulai memantau; berhenti setelah semua pemakainya selesai.</summary>
    public void Use(bool on)
    {
        _users += on ? 1 : -1;
        if (_users == 1 && on) Start();
        else if (_users == 0) Stop();
    }

    /// <summary>Isi contoh untuk pemeriksa tampilan.</summary>
    internal void Show(AppMatch match, List<RunningApp> apps, nint active)
    {
        (Match, _apps, Active) = (match, apps, active);
        Changed?.Invoke();
    }

    private void Start()
    {
        _source = new(new HwndSourceParameters("LekukJendela") { WindowStyle = 0, Width = 0, Height = 0 });
        _source.AddHook(OnMessage);
        ShellEvents.Start(_source.Handle);
        _app.Foreground.Changed += OnForeground;
        _app.Tick += OnTick;
        OnForeground(OverlayWindow.Foreground());
        _ = LoadAsync();
        Read();
    }

    private void Stop()
    {
        if (_source is null) return;
        ShellEvents.Stop(_source.Handle);
        _app.Foreground.Changed -= OnForeground;
        _app.Tick -= OnTick;
        _source.Dispose();
        _source = null;
    }

    private async Task LoadAsync()
    {
        _matchedAt = DateTime.Now;
        try
        {
            Match = new((await _app.Apps.GetAsync()).Select(a => new KnownApp(a.Name, a.Target, a.Path)));
            Read();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException) { } // tanpa daftar ini, nama diambil dari berkas programnya
    }

    private void OnForeground(nint hwnd)
    {
        // Kotak dialog mewakili jendela pemiliknya.
        if (!AppWindows.IsTaskbarWindow(hwnd) && AppWindows.OwnerOf(hwnd) is var owner && AppWindows.IsTaskbarWindow(owner)) hwnd = owner;
        if (AppWindows.IsTaskbarWindow(hwnd)) { Active = hwnd; _flashing.Remove(hwnd); }
        else if (ForegroundWatch.ClassOf(hwnd) is "Progman" or "WorkerW") Active = 0;
        else return;
        Changed?.Invoke();
        Soon();
    }

    private void OnTick()
    {
        // Jaring pengaman untuk perubahan yang tidak diberitakan, misalnya berpindah desktop virtual.
        if (DateTime.Now.Second % 3 == 0 && !_app.IsFullscreen) Read();
        if (DateTime.Now - _matchedAt > TimeSpan.FromMinutes(15)) _ = LoadAsync();
    }

    private nint OnMessage(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message != ShellEvents.Message) return 0;
        int what = (int)w;
        if (what == ShellEvents.MinimizeTarget)
        {
            Soon(); // penanda aktifnya ikut padam
            if (!_app.Settings.Current.DockMinimize || IconOf?.Invoke(ShellEvents.Minimizing(l)) is not { } place) return 0;
            ShellEvents.Aim(l, place);
            handled = true;
            return 1;
        }
        if (what == ShellEvents.Flash && l != Active) { _flashing.Add(l); Changed?.Invoke(); }
        else if (what is ShellEvents.Created or ShellEvents.Destroyed or ShellEvents.Activated or ShellEvents.FullscreenActivated or ShellEvents.Redraw or ShellEvents.Replaced or ShellEvents.MonitorChanged) Soon();
        return 0;
    }

    private void Soon() { if (!_settle.IsEnabled) _settle.Start(); }

    private void Read()
    {
        if (_source is null) return;
        Match.Own = [.. _app.Settings.Current.DockItems.SelectMany(i => i.Items.Append(i)).Where(i => i.Id.Length > 0).Select(i => i.Id)];
        var windows = _windows.Read();
        _flashing.IntersectWith(windows.Select(w => w.Handle));
        if (Active != 0 && windows.All(w => w.Handle != Active) && !AppWindows.IsTaskbarWindow(Active)) Active = 0; // yang belum berjudul tetap jendela aktif
        var groups = windows.GroupBy(w => Match.Find(w.Id, w.Path)).ToDictionary(g => g.Key, g => g.ToArray());
        // Yang sudah tampil tidak berpindah tempat; yang baru menyusul di belakang.
        var next = _apps.Where(a => groups.ContainsKey(a.App)).Select(a => a.App).Concat(groups.Keys).Distinct().Select(a => new RunningApp(a, groups[a])).ToList();
        bool same = next.Count == _apps.Count && next.Zip(_apps).All(p => p.First.App == p.Second.App && p.First.Windows.AsSpan().SequenceEqual(p.Second.Windows));
        _apps = next;
        if (!same) Changed?.Invoke();
    }

    public void Dispose() => Stop();
}
