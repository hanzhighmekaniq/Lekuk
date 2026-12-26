using System.Windows.Threading;
using Lekuk.Core;
using Lekuk.Core.Widgets;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App.Widgets;

/// <summary>Menampilkan widget di desktop sesuai pengaturan.</summary>
public sealed class WidgetHost : IDisposable
{
    private readonly AppServices _app;
    private readonly Dictionary<string, WidgetWindow> _windows = [];
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _raised;

    public WidgetHost(AppServices app)
    {
        _app = app;
        app.Settings.Changed += Sync;
        app.ThemeChanged += Repaint;
        app.Tick += Refresh;
        app.Media.Changed += RefreshMusic;
        app.Water.Changed += Refresh;
        app.Tasks.Changed += Refresh;
        app.Timers.Changed += Refresh;
        app.Notes.Changed += Refresh;
        app.Weather.Changed += Refresh;
        app.FullscreenChanged += UpdateVisibility;
        app.Foreground.Changed += OnForeground;
        // Setelah berpindah jendela, urutannya baru tenang sesaat kemudian.
        _settle.Tick += (_, _) => { _settle.Stop(); CheckDesktop(); };
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        Sync();
    }

    /// <summary>Area kerja monitor tempat widget baru ditaruh, dalam satuan tampilan.</summary>
    public static (double Width, double Height) MainArea()
    {
        var area = DisplayInfo.WorkAreas().FirstOrDefault(a => a.IsPrimary);
        return area.Scale > 0 ? (area.Width / area.Scale, area.Height / area.Scale) : (1280, 720);
    }

    public static (double Width, double Height) AreaOf(Widget widget)
    {
        var area = DisplayInfo.WorkAreas().FirstOrDefault(a => a.Device == widget.Monitor);
        return area.Scale > 0 ? (area.Width / area.Scale, area.Height / area.Scale) : MainArea();
    }

    /// <returns>Salah bila jumlahnya sudah mencapai batas.</returns>
    public static bool Add(AppServices app, WidgetKind kind, WidgetSize size, Func<Widget, Widget>? adjust = null)
    {
        if (app.Settings.Current.Widgets.Length >= AppSettings.MaxWidgets) return false;
        var (width, height) = MainArea();
        app.Settings.Update(s =>
        {
            var (x, y) = WidgetGrid.FindFree(s.Widgets, size, width, height, s.WidgetMargin);
            var widget = new Widget(Guid.NewGuid().ToString("N")[..8], kind, size, x, y);
            s.Widgets = [.. s.Widgets, adjust?.Invoke(widget) ?? widget];
            s.WidgetsOn = true;
        });
        return true;
    }

    public static void Change(AppServices app, string id, Func<Widget, Widget> change) =>
        app.Settings.Update(s => s.Widgets = [.. s.Widgets.Select(w => w.Id == id ? change(w) : w)]);

    public static void Remove(AppServices app, string id) => app.Settings.Update(s => s.Widgets = [.. s.Widgets.Where(w => w.Id != id)]);

    public static void RemoveNote(AppServices app, long note) =>
        app.Settings.Update(s => s.Widgets = [.. s.Widgets.Where(w => w.Kind != WidgetKind.Note || w.Note != note)]);

    /// <summary>Menyusun semua widget kembali dari pojok kanan atas layar utama.</summary>
    public static void Arrange(AppServices app)
    {
        var (width, height) = MainArea();
        app.Settings.Update(s => s.Widgets = WidgetGrid.Arrange(s.Widgets, width, height, s.WidgetMargin));
    }

    /// <summary>Menyalakan widget; yang pertama kali langsung mendapat beberapa contoh.</summary>
    public static void Enable(AppServices app, bool on)
    {
        app.Settings.Update(s => s.WidgetsOn = on);
        if (!on || app.Settings.Current.Widgets.Length > 0) return;
        Add(app, WidgetKind.Overview, WidgetSize.Wide);
        Add(app, WidgetKind.Weather, WidgetSize.Small);
        Add(app, WidgetKind.Tasks, WidgetSize.Small);
    }

    private void Sync()
    {
        var s = _app.Settings.Current;
        var wanted = s.WidgetsOn ? s.Widgets : [];
        foreach (string gone in _windows.Keys.Except(wanted.Select(w => w.Id)).ToList())
        {
            _windows.Remove(gone, out var window);
            window!.Leave();
        }
        foreach (var widget in wanted)
        {
            if (_windows.TryGetValue(widget.Id, out var known)) { known.Apply(widget); continue; }
            var window = _windows[widget.Id] = new(_app, widget);
            window.Open();
            if (_raised) window.Raise(true);
        }
    }

    private void UpdateVisibility() { foreach (var w in _windows.Values) w.UpdateVisibility(); }

    private void RefreshMusic()
    {
        if (_app.IsFullscreen) return;
        foreach (var window in _windows.Values)
            if (window.Kind == WidgetKind.Music) window.Refresh();
    }

    private void Refresh()
    {
        if (_app.IsFullscreen) return;
        foreach (var window in _windows.Values) window.Refresh();
    }

    private void Repaint() { foreach (var window in _windows.Values) window.Rebuild(); }

    private void OnForeground(nint hwnd)
    {
        if (_windows.Count == 0) return;
        CheckDesktop();
        _settle.Stop();
        _settle.Start();
    }

    // Win+D menaikkan desktop ke depan semua jendela, termasuk widget; selama itu widget ikut dinaikkan.
    private void CheckDesktop()
    {
        if (_windows.Count == 0) return;
        bool raised = _raised ? ForegroundWatch.IsOnDesktop(OverlayWindow.Foreground()) && !_app.IsFullscreen
            : _windows.Values.First().IsBehindDesktop;
        if (raised == _raised) return;
        _raised = raised;
        foreach (var window in _windows.Values) window.Raise(raised);
    }

    private void OnDisplay(object? sender, EventArgs e) => _settle.Dispatcher.BeginInvoke(() => { foreach (var window in _windows.Values) window.Place(); });

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        _app.Settings.Changed -= Sync;
        _app.ThemeChanged -= Repaint;
        _app.Tick -= Refresh;
        _app.Media.Changed -= RefreshMusic;
        _app.Water.Changed -= Refresh;
        _app.Tasks.Changed -= Refresh;
        _app.Timers.Changed -= Refresh;
        _app.Notes.Changed -= Refresh;
        _app.Weather.Changed -= Refresh;
        _app.Foreground.Changed -= OnForeground;
        _app.FullscreenChanged -= UpdateVisibility;
        _settle.Stop();
        foreach (var window in _windows.Values) window.Close();
        _windows.Clear();
    }
}
