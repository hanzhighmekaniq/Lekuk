using System.Windows.Threading;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App.Docking;

/// <summary>Menampilkan Dock di tiap layar dan mengatur taskbar Windows sesuai pengaturan.</summary>
public sealed class DockHost : IDisposable
{
    private readonly AppServices _app;
    private readonly TaskbarHider _taskbar;
    private readonly Dictionary<string, DockWindow> _windows = [];
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool? _hideTaskbar;
    private nint _active;
    private bool _on, _seeding, _checkingTrash;
    private (string Look, DockItem[] Items) _shown = ("", []);

    public DockHost(AppServices app)
    {
        _app = app;
        _taskbar = new(app.Folder);
        Running = new(app) { IconOf = IconOf };
        Pictures = new(Running);
        Actions = new(app, this);
        Menus = new(app, this);
        Peek = new(app, this);
        Running.Changed += OnRunning;
        Glass.Changed += Refresh;
        // Jendela yang digeser tidak dikabarkan ke mana-mana; hanya dipantau bila Dock harus menghindarinya.
        _watch.Tick += (_, _) => { foreach (var w in _windows.Values.ToArray()) w.CheckSpace(); };
        app.Settings.Changed += Sync;
        app.ThemeChanged += Refresh;
        app.Tick += OnTick;
        app.Media.Changed += OnMedia;
        app.System.Changed += OnSystem;
        app.Foreground.Changed += OnForeground;
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        Sync();
    }

    public RunningApps Running { get; }
    public WindowPictures Pictures { get; }
    public DockPeek Peek { get; }
    public Glass Glass => _app.Glass;
    public DockActions Actions { get; }
    public DockMenus Menus { get; }
    public IEnumerable<DockWindow> Windows => _windows.Values;

    public void OpenTray(ScreenRect icon, bool above) => TrayIcons.Open(_app, _taskbar, icon, above);

    /// <summary>Diperiksa di latar belakang, karena Tempat Sampah yang penuh lama dihitung.</summary>
    public bool IsTrashEmpty { get; private set; } = true;

    /// <summary>Isi Dock beserta jendelanya; aplikasi berjalan yang tidak tersemat menyusul setelah aplikasi tersemat terakhir.</summary>
    public List<(DockItem? Pin, RunningApp? Running)> Entries()
    {
        var s = _app.Settings.Current;
        var free = Running.Apps.ToList();
        var list = new List<(DockItem?, RunningApp?)>();
        int after = 0;
        foreach (var item in s.DockItems)
        {
            RunningApp? mine = null;
            foreach (var one in item.Kind == DockKind.Group ? item.Items : [item])
            {
                // Aplikasi yang tersemat dua kali, misalnya juga di dalam grup, tampak berjalan di kedua tempatnya.
                if (Running.Apps.FirstOrDefault(r => Running.Match.Is(one, r.App)) is not { } found) continue;
                free.Remove(found);
                mine = mine is null ? found : mine with { Windows = [.. mine.Windows, .. found.Windows] };
            }
            list.Add((item, mine));
            if (item.Kind is DockKind.App or DockKind.Group || after == 0 && item.Kind is DockKind.Start or DockKind.Search) after = list.Count;
        }
        if (s.DockRunning) list.InsertRange(after, free.Select(r => ((DockItem?)null, (RunningApp?)r)));
        return list;
    }

    private void Sync()
    {
        var s = _app.Settings.Current;
        bool hide = s.DockOn && s.DockHideTaskbar;
        if (_hideTaskbar != hide)
        {
            _hideTaskbar = hide;
            ApplyTaskbar(hide);
        }
        if (_on != s.DockOn)
        {
            _on = s.DockOn;
            Running.Use(_on);
            if (_on) CheckTrash(); else { Peek.Close(); if (!s.StageOn) Pictures.Clear(); }
        }
        if (_on && !s.DockSeeded) _ = SeedAsync();
        var now = (Look(s), s.DockItems);
        bool changed = _shown.Look != now.Item1 || !_shown.Items.AsSpan().SequenceEqual(now.DockItems);
        _shown = now;
        _watch.IsEnabled = _on && s.DockHiding == DockHiding.WhenCovered;
        Arrange();
        // Isinya bisa sama tetapi objeknya baru; ikon harus memegang yang terbaru supaya bisa diubah.
        if (changed) Refresh(); else OnRunning();
    }

    private static string Look(AppSettings s) => string.Join('|',
        s.Theme, s.Accent, s.StartLogo, s.StartImage, s.DockTheme, s.DockMaterial, s.DockBlur, s.DockOpacity, s.DockBorder, s.DockCorner, s.DockSize, s.DockMagnify, s.DockSpacing, s.DockMargin,
        s.DockLayout, s.DockPlace, s.DockSpace, s.DockHiding, s.DockRunning, s.DockLabels, s.DockSystem, s.DockTray, s.DockFade, s.DockIconFolder, s.DockHideTaskbar);

    private void Arrange()
    {
        var s = _app.Settings.Current;
        IReadOnlyList<MonitorBounds> monitors = !_on ? [] : s.DockAllScreens ? DisplayInfo.All() : [DisplayInfo.Primary()];
        foreach (string gone in _windows.Keys.Where(d => monitors.All(m => m.Device != d)).ToList())
        {
            _windows[gone].Close();
            _windows.Remove(gone);
        }
        foreach (var monitor in monitors)
        {
            if (_windows.TryGetValue(monitor.Device, out var window)) { window.MoveTo(monitor); continue; }
            _windows[monitor.Device] = window = new DockWindow(_app, this, monitor);
            window.Open();
        }
    }

    private ScreenRect? IconOf(nint window)
    {
        var app = Running.Of(window)?.Windows.First(w => w.Handle == window);
        var dock = _windows.GetValueOrDefault(app?.Monitor ?? "") ?? _windows.Values.FirstOrDefault();
        return dock?.Tiles.FirstOrDefault(t => t.Running?.Windows.Any(w => w.Handle == window) == true) is { } tile ? dock.PlaceOf(tile) : null;
    }

    private void Refresh() { foreach (var w in _windows.Values.ToArray()) w.Apply(); }
    private void OnRunning()
    {
        foreach (var w in _windows.Values.ToArray()) w.Sync();
        Pictures.Prune();
        Peek.Renew();
        if (_on && _active != Running.Active) Photograph(_active, _active = Running.Active);
    }

    // Jendela yang diperkecil tidak bisa dipotret lagi, jadi gambarnya diambil selagi masih dipakai.
    private async void Photograph(nint left, nint now)
    {
        if (_app.IsFullscreen) return;
        if (left != 0) _ = Pictures.Take(left);
        await Task.Delay(1500);
        if (now != 0 && _on && now == Running.Active && !_app.IsFullscreen) _ = Pictures.Take(now);
    }

    private void OnSystem() { foreach (var w in _windows.Values.ToArray()) w.RefreshStatus(); }
    private void OnMedia() { if (_app.Settings.Current.DockItems.Any(i => i.Kind == DockKind.Player)) OnRunning(); }
    private void OnForeground(nint hwnd) { foreach (var w in _windows.Values.ToArray()) w.CheckSpace(); }
    private void OnDisplay(object? sender, EventArgs e) => _watch.Dispatcher.BeginInvoke(() => { Arrange(); Refresh(); });

    private void OnTick()
    {
        _taskbar.Keep();
        foreach (var w in _windows.Values.ToArray()) { w.CheckSpace(); w.RefreshStatus(); }
        if (_on && DateTime.Now.Second % 5 == 0) CheckTrash();
    }

    public async void CheckTrash()
    {
        if (_checkingTrash || !_app.Settings.Current.DockItems.Any(i => i.Kind == DockKind.Trash)) return;
        _checkingTrash = true;
        bool empty = await Task.Run(ShellPlaces.IsRecycleBinEmpty);
        _checkingTrash = false;
        if (empty == IsTrashEmpty) return;
        IsTrashEmpty = empty;
        OnRunning();
    }

    /// <summary>Aplikasi yang tersemat di taskbar Windows, sebagai isi Dock.</summary>
    internal static async Task<DockItem[]> TaskbarAsync(AppServices app)
    {
        var apps = await app.Apps.GetAsync();
        var match = new AppMatch(apps.Select(a => new KnownApp(a.Name, a.Target, a.Path)));
        var pinned = await StaTask.Run(ShortcutFiles.Pinned);
        return [.. pinned.Select(p => DockActions.Keep(app.Folder, p, match))];
    }

    /// <summary>Saat pertama kali dinyalakan, Dock langsung berisi aplikasi yang tersemat di taskbar.</summary>
    private async Task SeedAsync()
    {
        if (_seeding) return;
        _seeding = true;
        try
        {
            var items = await TaskbarAsync(_app);
            _app.Settings.Update(s =>
            {
                s.DockSeeded = true;
                if (!s.DockItems.AsSpan().SequenceEqual(DockItem.Defaults)) return;
                var apps = items.Concat(s.DockItems.Where(i => i.Kind == DockKind.App)).DistinctBy(i => i.Target.ToLowerInvariant());
                s.DockItems = DockItem.Clean([new(DockKind.Start), .. apps, .. s.DockItems.Where(i => i.Kind is not (DockKind.App or DockKind.Start))]);
            });
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or System.IO.IOException or UnauthorizedAccessException) { _app.Settings.Update(s => s.DockSeeded = true); }
        finally { _seeding = false; }
    }

    private async void ApplyTaskbar(bool hide)
    {
        if (!hide) { await _taskbar.ShowAsync(); Refresh(); return; }
        if (await _taskbar.HideAsync() is not { } problem) { _taskbar.Keep(); Refresh(); return; }
        _app.Settings.Update(s => s.DockHideTaskbar = false);
        _app.Alerts.Show(new(T("Taskbar tidak disembunyikan"), problem, "\uE7BA"));
    }

    public void Dispose()
    {
        _app.Settings.Changed -= Sync;
        _app.Tick -= OnTick;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        _watch.Stop();
        foreach (var w in _windows.Values.ToArray()) w.Close();
        _windows.Clear();
        _on = false;
        Peek.Dispose();
        Running.Dispose();
        Glass.Changed -= Refresh;
        _taskbar.Dispose();
    }
}

/// <summary>Pekerjaan shell yang harus berjalan di thread STA, di luar thread tampilan.</summary>
public static class StaTask
{
    public static Task<TResult> Run<TResult>(Func<TResult> work)
    {
        var done = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = true, Name = "Shell" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }
}
