using System.Windows.Threading;
using Lekuk.App.Pages;
using Lekuk.Core;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App.Docking;

/// <summary>Menampilkan bar atas di tiap layar sesuai pengaturan.</summary>
public sealed class BarHost : IDisposable
{
    private readonly AppServices _app;
    private readonly DockHost _dock;
    private readonly Dictionary<string, BarWindow> _windows = [];
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _edge = new() { Interval = TimeSpan.FromMilliseconds(48) };
    private bool _on;
    private string _look = "";
    private ShadeWindow? _shade, _finder;

    /// <summary>Panel Pusat Kontrol dan panel pencarian di pojok kanan; dibuat saat pertama kali diperlukan.</summary>
    internal ShadeWindow Shade => _shade ??= new(_app, T("Pusat Kontrol"), (leave, focus) => new ControlPage(_app, 4, leave, focus));
    internal ShadeWindow Finder => _finder ??= new(_app, T("Cari"), (leave, focus) => new SearchPage(_app, 460, leave, focus));
    private readonly Dictionary<NotchPage, ShadeWindow> _panels = [];
    internal ShadeWindow Panel(NotchPage id)
    {
        if (_panels.TryGetValue(id, out var panel)) return panel;
        var page = PageCatalog.Get(id);
        return _panels[id] = new(_app, T(page.Title), (_, focus) =>
            id == NotchPage.Chat ? new ChatPage(_app, focus) : page.Create(_app));
    }

    private IEnumerable<ShadeWindow> Panels => _panels.Values.Append(_shade).Append(_finder).OfType<ShadeWindow>();
    internal bool HasPanelOn(string device) => Panels.Any(p => p.IsVisible && p.Device == device);
    /// <param name="but">Panel yang dibiarkan terbuka.</param>
    internal void CloseShade(ShadeWindow? but = null) { foreach (var panel in Panels) if (panel != but) panel.Dismiss(false); }

    public BarHost(AppServices app, DockHost dock)
    {
        (_app, _dock) = (app, dock);
        _edge.Tick += (_, _) =>
        {
            var cursor = DisplayInfo.Cursor();
            foreach (var bar in _windows.Values) bar.CheckEdge(cursor);
        };
        app.Settings.Changed += Sync;
        app.ThemeChanged += Apply;
        app.Tick += OnTick;
        app.System.Changed += Refresh;
        app.Foreground.Changed += OnForeground;
        dock.Running.Changed += Refresh;
        dock.Glass.Changed += Apply;
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        Sync();
    }

    private void Sync()
    {
        var s = _app.Settings.Current;
        if (_on != s.BarOn) { _on = s.BarOn; _dock.Running.Use(_on); if (!_on) CloseShade(); }
        Arrange();
        _edge.IsEnabled = _on && (s.BarAutoHide || s.BarHideMaximized);
        string look = string.Join('|', s.BarOn, s.BarAllScreens, s.Theme, s.Accent, s.StartLogo, s.StartImage, string.Join(',', s.BarLeft), string.Join(',', s.BarRight), s.BarHeight, s.BarMaterial, s.BarColor, s.BarOpacity, s.BarAutoHide, s.BarHideMaximized, s.BarDate, s.BarSeconds, s.BarBatteryPercent, s.Clock, s.NotchMonitor, s.NotchOffset, s.ScalePercent, s.SurfaceColor, s.ShowMusicInBar && s.LyricsInBar);
        if (look == _look) return;
        _look = look;
        Apply();
    }

    private void Arrange()
    {
        var s = _app.Settings.Current;
        IReadOnlyList<MonitorBounds> monitors = !_on ? [] : s.BarAllScreens ? DisplayInfo.All() : [DisplayInfo.Primary()];
        foreach (string gone in _windows.Keys.Where(d => monitors.All(m => m.Device != d)).ToList())
        {
            _windows[gone].Close();
            _windows.Remove(gone);
        }
        foreach (var monitor in monitors)
        {
            if (_windows.TryGetValue(monitor.Device, out var window)) { window.MoveTo(monitor); continue; }
            _windows[monitor.Device] = window = new BarWindow(_app, _dock, monitor) { Owns = this };
            window.Open();
        }
    }

    private void Apply()
    {
        if (!_windows.ContainsKey(_app.NotchMonitor.Device) || !_app.Settings.Current.BarAutoHide) _app.HideIdleNotch(false);
        foreach (var w in _windows.Values) { w.Apply(); w.CheckSpace(); }
    }
    private void Refresh() { foreach (var w in _windows.Values) w.Refresh(); }
    private void OnForeground(nint hwnd) { foreach (var w in _windows.Values) w.CheckSpace(); }
    private void OnTick() { foreach (var w in _windows.Values) { w.CheckSpace(); w.Refresh(); } }
    private void OnDisplay(object? sender, EventArgs e) => _dispatcher.BeginInvoke(() => { Arrange(); Apply(); });

    public void Dispose()
    {
        _edge.Stop();
        _app.Settings.Changed -= Sync;
        _app.Glass.Changed -= Apply;
        _app.Tick -= OnTick;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        foreach (var w in _windows.Values) w.Close();
        _windows.Clear();
        foreach (var panel in Panels) panel.Close();
    }
}
