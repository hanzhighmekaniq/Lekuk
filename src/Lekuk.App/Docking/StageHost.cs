using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Docking;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App.Docking;

/// <summary>Stage Manager: aplikasi yang baru dipakai berjajar di tepi layar dengan gambar jendelanya.</summary>
public sealed class StageHost : IDisposable
{
    private const int PictureWidth = 480;
    private readonly AppServices _app;
    private readonly DockHost _dock;
    private readonly Dictionary<string, StageWindow> _windows = [];
    private readonly Dictionary<nint, ImageSource> _pictures = [];
    private readonly HashSet<nint> _taking = [];
    private readonly Recency<string> _order = new();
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
        _watch.Tick += (_, _) => { foreach (var w in _windows.Values) w.CheckSpace(); };
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        SystemEvents.UserPreferenceChanged += OnWorkArea; // Dock dan bar memesan atau melepas tempatnya
        Sync();
    }

    public ImageSource? Picture(nint window) => _pictures.GetValueOrDefault(window);

    /// <summary>Aplikasi untuk layar ini, yang terbaru lebih dulu, tanpa yang sedang dipakai.</summary>
    public IReadOnlyList<RunningApp> For(string device)
    {
        var apps = _dock.Running.Apps.ToDictionary(a => a.App.Target);
        var active = _dock.Running.Of(_dock.Running.Active);
        return [.. _order.Items.Where(apps.ContainsKey).Select(t => apps[t]).Where(a => a.App != active?.App).Select(a => a with { Windows = [.. a.Windows.Where(w => w.Monitor == device)] })
            .Where(a => a.Windows.Length > 0).Take(_app.Settings.Current.StageCount)];
    }

    private void Sync()
    {
        var s = _app.Settings.Current;
        if (_on != s.StageOn)
        {
            _on = s.StageOn;
            _dock.Running.Use(_on);
            _watch.IsEnabled = _on;
            if (!_on) _pictures.Clear(); else OnRunning(); // pemantaunya bisa sudah berjalan untuk Dock, jadi tidak ada kabar baru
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

    private void Refresh() { foreach (var w in _windows.Values) w.Refresh(); }
    private void OnWorkArea(object sender, UserPreferenceChangedEventArgs e) => _watch.Dispatcher.BeginInvoke(() => { foreach (var w in _windows.Values) w.Locate(); });
    private void OnDisplay(object? sender, EventArgs e) => _watch.Dispatcher.BeginInvoke(() => { Arrange(); Refresh(); foreach (var w in _windows.Values) w.Locate(); });

    private void OnRunning()
    {
        if (!_on) return;
        var running = _dock.Running;
        _order.Keep([.. running.Apps.Select(a => a.App.Target)]);
        foreach (nint gone in _pictures.Keys.Where(h => running.Of(h) is null).ToList()) _pictures.Remove(gone);
        if (running.Active != _active)
        {
            nint left = _active;
            _active = running.Active;
            _waiting = true;
            if (left != 0) _picture = Take(left); // jendela yang baru ditinggalkan masih utuh di layar
        }
        // Jendela yang baru dibuka sudah aktif sebelum masuk daftar.
        if (_waiting && running.Of(_active) is { } now)
        {
            _waiting = false;
            _order.Touch(now.App.Target);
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

    /// <summary>Memotret ulang jendela yang masih terlihat, saat jajarannya dibuka.</summary>
    public void Renew(string device) { foreach (var window in For(device).SelectMany(a => a.Windows.Take(2))) _ = Take(window.Handle); }

    private async Task Take(nint window)
    {
        if (!_taking.Add(window)) return;
        var picture = IconLoader.ToImage(await Task.Run(() => WindowPicture.Read(window, PictureWidth)));
        _taking.Remove(window);
        if (picture is null || !_on || _dock.Running.Of(window) is null) return;
        _pictures[window] = picture;
        Refresh();
    }

    /// <summary>Contoh untuk pemeriksa tampilan.</summary>
    internal void Show(IEnumerable<string> order, IEnumerable<(nint, ImageSource)> pictures)
    {
        foreach (string target in order.Reverse()) _order.Touch(target);
        foreach (var (window, picture) in pictures) _pictures[window] = picture;
    }

    public void Dispose()
    {
        _app.Settings.Changed -= Sync;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        SystemEvents.UserPreferenceChanged -= OnWorkArea;
        _watch.Stop();
        foreach (var w in _windows.Values) w.Close();
        _windows.Clear();
        _pictures.Clear();
    }
}
