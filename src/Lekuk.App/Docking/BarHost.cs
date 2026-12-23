using System.Windows.Threading;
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
    private bool _on;
    private string _look = "";

    public BarHost(AppServices app, DockHost dock)
    {
        (_app, _dock) = (app, dock);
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
        if (_on != s.BarOn) { _on = s.BarOn; _dock.Running.Use(_on); }
        Arrange();
        string look = string.Join('|', s.Theme, s.Accent, s.StartLogo, s.StartImage, string.Join(',', s.BarLeft), string.Join(',', s.BarRight), s.BarHeight, s.BarMaterial, s.BarColor, s.BarOpacity, s.BarHideMaximized, s.BarDate, s.BarSeconds, s.BarBatteryPercent, s.Clock, s.NotchMonitor, s.NotchOffset, s.ScalePercent, s.SurfaceColor);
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
            _windows[monitor.Device] = window = new BarWindow(_app, _dock, monitor);
            window.Open();
        }
    }

    private void Apply() { foreach (var w in _windows.Values) w.Apply(); }
    private void Refresh() { foreach (var w in _windows.Values) w.Refresh(); }
    private void OnForeground(nint hwnd) { foreach (var w in _windows.Values) w.CheckSpace(); }
    private void OnTick() { foreach (var w in _windows.Values) { w.CheckSpace(); w.Refresh(); } }
    private void OnDisplay(object? sender, EventArgs e) => _dispatcher.BeginInvoke(() => { Arrange(); Apply(); });

    public void Dispose()
    {
        _app.Settings.Changed -= Sync;
        _app.Tick -= OnTick;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        foreach (var w in _windows.Values) w.Close();
        _windows.Clear();
    }
}
