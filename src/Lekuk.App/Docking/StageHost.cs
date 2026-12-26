using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Docking;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App.Docking;

/// <summary>Stage Manager: jendela mengikuti urutan Dock dan berjajar di tepi layar dengan gambar jendelanya.</summary>
public sealed class StageHost : IDisposable
{
    private readonly AppServices _app;
    private readonly DockHost _dock;
    private readonly Dictionary<string, StageWindow> _windows = [];
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private bool _on, _waiting;
    private nint _active;
    private Task _picture = Task.CompletedTask;

    public StageHost(AppServices app, DockHost dock)
    {
        (_app, _dock) = (app, dock);
        app.Settings.Changed += Sync;
        app.ThemeChanged += Refresh;
        dock.Running.Changed += OnRunning;
        dock.Pictures.Changed += OnPicture;
        _watch.Tick += (_, _) => { foreach (var w in _windows.Values.ToArray()) w.CheckSpace(); };
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        SystemEvents.UserPreferenceChanged += OnWorkArea; // Dock dan bar memesan atau melepas tempatnya
        Sync();
    }

    public ImageSource? Picture(nint window) => _dock.Pictures.Of(window);

    // Satu kartu per HWND, termasuk yang aktif. Grup dan pin ganda mengikuti
    // kemunculan pertama di Dock. Jendela yang tak ditampilkan Dock tetap tersedia.
    public IReadOnlyList<RunningApp> For(string device)
    {
        var windows = _dock.Running.Apps.SelectMany(a => a.Windows
            .Where(w => w.Monitor == device).Select(w => a with { Windows = [w] }))
            .ToDictionary(a => a.Windows[0].Handle);
        var order = _dock.Entries().Where(e => e.Running is not null)
            .SelectMany(e => e.Running!.Windows).Select(w => w.Handle);
        return [.. order.Concat(windows.Keys).Distinct().Where(windows.ContainsKey).Select(h => windows[h])];
    }

    private void Sync()
    {
        var s = _app.Settings.Current;
        if (_on != s.StageOn)
        {
            _on = s.StageOn;
            _dock.Running.Use(_on);
            _watch.IsEnabled = _on;
            if (_on) OnRunning(); else if (!s.DockOn) _dock.Pictures.Clear(); // pemantaunya bisa sudah berjalan untuk Dock, jadi tidak ada kabar baru
        }
        Arrange();
        Refresh();
    }

    private void Arrange()
    {
        IReadOnlyList<MonitorBounds> monitors = _on ? DisplayInfo.All() : [];
        foreach (string gone in _windows.Keys.Where(d => monitors.All(m => m.Device != d)).ToList())
        {
            _windows[gone].Close();
            _windows.Remove(gone);
        }
        foreach (var monitor in monitors)
        {
            if (_windows.TryGetValue(monitor.Device, out var window)) { window.MoveTo(monitor); continue; }
            _windows[monitor.Device] = window = new StageWindow(_app, _dock, this, monitor);
            window.Open();
        }
    }

    private void Refresh() { foreach (var w in _windows.Values.ToArray()) w.Refresh(); }
    private void OnWorkArea(object sender, UserPreferenceChangedEventArgs e) => _watch.Dispatcher.BeginInvoke(() => { foreach (var w in _windows.Values.ToArray()) w.Locate(); });
    private void OnDisplay(object? sender, EventArgs e) => _watch.Dispatcher.BeginInvoke(() => { Arrange(); Refresh(); foreach (var w in _windows.Values.ToArray()) w.Locate(); });

    private void OnRunning()
    {
        if (!_on) return;
        var running = _dock.Running;
        if (running.Active != _active)
        {
            nint left = _active;
            _active = running.Active;
            _waiting = true;
            if (left != 0) _picture = _dock.Pictures.Take(left); // jendela yang baru ditinggalkan masih utuh di layar
        }
        // Jendela yang baru dibuka sudah aktif sebelum masuk daftar.
        if (_waiting && running.Of(_active) is { } now)
        {
            _waiting = false;
            if (_app.Settings.Current.StageSingle) MinimizeOthers(now.App, _active);
        }
        Refresh();
    }

    private async void MinimizeOthers(KnownApp app, nint active)
    {
        // Jendela yang sudah mengecil tidak bisa dipotret, jadi gambarnya ditunggu sebentar.
        await Task.WhenAny(_picture, Task.Delay(300));
        if (active != _active || !_on) return;
        string? device = _dock.Running.Of(active)?.Windows.First(w => w.Handle == active).Monitor;
        foreach (var window in _dock.Running.Apps.Where(a => a.App != app).SelectMany(a => a.Windows))
            // Yang sengaja dibuat selalu di atas, misalnya video kecil, dibiarkan.
            if (window.Monitor == device && !AppWindows.IsMinimized(window.Handle) && !AppWindows.IsTopmost(window.Handle)) AppWindows.Minimize(window.Handle);
    }

    private void OnPicture(nint window)
    {
        if (_on) foreach (var view in _windows.Values) view.UpdatePicture(window);
    }

    internal void Show(IEnumerable<(nint, ImageSource)> pictures)
    {
        foreach (var (window, picture) in pictures) _dock.Pictures.Put(window, picture);
    }

    public void Dispose()
    {
        _app.Settings.Changed -= Sync;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        SystemEvents.UserPreferenceChanged -= OnWorkArea;
        _watch.Stop();
        foreach (var w in _windows.Values.ToArray()) w.Close();
        _windows.Clear();
        _dock.Pictures.Changed -= OnPicture;
    }
}
