using Lekuk.Core.Control;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <param name="Device">Layar tempat tombolnya diklik.</param>
/// <param name="Center">Titik tengah tombolnya dari kiri layar, 0 sampai 1.</param>
/// <param name="FromTop">Tombolnya di bar atas, jadi menunya turun dari sana.</param>
public sealed record StartAnchor(string Device, double Center, bool FromTop);

/// <summary>Membuka Menu Mulai dari Dock, bar atas, pintasan, atau tombol Windows.</summary>
public sealed class StartHost : IDisposable
{
    private readonly AppServices _app;
    private readonly DockHost _dock;
    private StartWindow? _window;
    private bool _busy;

    public StartHost(AppServices app, DockHost dock)
    {
        (_app, _dock) = (app, dock);
        app.ToggleStart = Toggle;
        app.StartOnTop = () => _window is { IsOpen: true } menu ? menu.TopDevice : null;
        app.Input.Pressed += OnHotkey;
        app.Input.WindowsKey += OnWindowsKey;
    }

    private void OnHotkey(HotkeyAction action) { if (action == HotkeyAction.Launcher) Toggle(null); }
    private void OnWindowsKey() => Toggle(null);

    public async void Toggle(StartAnchor? anchor)
    {
        if (_window is { IsOpen: true }) { _window.Dismiss(true); return; }
        if (_busy) return;
        _busy = true;
        try
        {
            _window ??= new(_app, _dock);
            await _window.OpenAsync(anchor ?? DockAnchor());
            // Pertama kali, membaca sematan Windows bisa beberapa detik; menunya sudah tampil selama itu.
            if (!_app.Settings.Current.StartSeeded) { await SeedAsync(); _window.Fill(); }
        }
        finally { _busy = false; }
    }

    // Lewat keyboard, menunya muncul di atas tombolnya bila tombolnya ada di Dock.
    private StartAnchor? DockAnchor()
    {
        string device = DisplayInfo.AtCursor().Device;
        return _dock.Windows.FirstOrDefault(w => w.Device == device) is { } dock && dock.Tiles.FirstOrDefault(t => t.Kind == DockKind.Start) is { } tile ? new(device, dock.CenterOf(tile), false)
            : _app.Settings.Current is { BarOn: true } s && s.BarLeft.Contains(BarItem.Logo) ? new(device, 0, true) : null;
    }

    /// <summary>Saat pertama dibuka, sematannya sama dengan Menu Mulai Windows.</summary>
    private async Task SeedAsync()
    {
        if (_app.Settings.Current.StartSeeded) return;
        try
        {
            var apps = await _app.Apps.GetAsync();
            var match = new AppMatch(apps.Select(a => new KnownApp(a.Name, a.Target, a.Path)));
            var pins = StartLayout.Read(await WindowsUser.StartLayoutAsync(_app.Folder));
            var items = await StaTask.Run(() => pins.Select(p => Resolve(p, match, apps)).OfType<DockItem>().DistinctBy(i => i.Target.ToLowerInvariant()).ToArray());
            _app.Settings.Update(s => { s.StartSeeded = true; if (s.StartPins.Length == 0) s.StartPins = items; });
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or System.IO.IOException or UnauthorizedAccessException) { _app.Settings.Update(s => s.StartSeeded = true); }
    }

    private static DockItem? Resolve(StartPin pin, AppMatch match, IReadOnlyList<InstalledApp> apps)
    {
        if (pin.Id.Length > 0) return apps.FirstOrDefault(a => a.Target.Equals(AppMatch.Folder + pin.Id, StringComparison.OrdinalIgnoreCase)) is { } app ? new(DockKind.App, app.Name, app.Target) : null;
        string file = Environment.ExpandEnvironmentVariables(pin.Link);
        if (!System.IO.File.Exists(file)) return null;
        var link = ShortcutFiles.Read(file);
        return match.Pin(link.Name, link.Path, link.Id, link.Target, link.Arguments);
    }

    public void Dispose()
    {
        _app.Input.Pressed -= OnHotkey;
        _app.Input.WindowsKey -= OnWindowsKey;
        _window?.Close();
    }
}
