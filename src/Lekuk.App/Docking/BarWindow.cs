using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Bar tipis di atas layar, di balik notch.</summary>
public sealed class BarWindow : Window
{
    /// <summary>Ruang untuk notch tertutup di tengah layar utama.</summary>
    private double NotchSpace => _app.Settings.Current is { ShowMusicInBar: true, LyricsInBar: true } s ? IdleBar.LyricMost * NotchRules.Scale(s.ScalePercent, Wide) / 100.0 : 400;

    private readonly AppServices _app;
    private readonly DockHost _host;
    private readonly DockPlate _plate = new();
    private readonly StatusStrip _left, _right;
    private readonly TranslateTransform _slide = new();
    private AppBar? _bar;
    private nint _hwnd;
    private MonitorBounds _monitor;
    private double _dpi = 1;
    private bool _full, _hide, _moving, _maximized, _shared;
    private readonly BarHover _hover = new();
    private double _destination;

    public BarWindow(AppServices app, DockHost host, MonitorBounds monitor)
    {
        (_app, _host, _monitor) = (app, host, monitor);
        (Title, WindowStyle, AllowsTransparency, Background, ResizeMode) = (T("Bar atas"), WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, UseLayoutRounding, WindowStartupLocation, Topmost) = (false, false, true, WindowStartupLocation.Manual, true);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
        SetResourceReference(FontFamilyProperty, "TextFont");
        _left = new(app, host, this, false) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0, 0, 0) };
        _right = new(app, host, this, false) { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0) };
        _left.LogoClicked = _right.LogoClicked = area => app.ToggleStart(new(_monitor.Device, (area.X + area.Width / 2) / Math.Max(1, ActualWidth), true));
        var grid = new Grid { RenderTransform = _slide, ClipToBounds = true };
        grid.Children.Add(_plate);
        grid.Children.Add(_left);
        grid.Children.Add(_right);
        Content = grid;
    }

    public string Device => _monitor.Device;
    internal (int X, int Y)? Fixed { get; init; }
    /// <summary>Panel Pusat Kontrol, dipakai bersama oleh bar di semua layar.</summary>
    internal BarHost? Owns { get; init; }
    private AppSettings Settings => _app.Settings.Current;
    private double Wide => _monitor.Width / _dpi;

    public void Open()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakeOverlay(_hwnd);
        HwndSource.FromHwnd(_hwnd)!.AddHook(OnMessage);
        Guard.Keep(this);
        if (Owns is { } bars) _left.Shade = _right.Shade = new(() => bars.Shade, () => bars.Finder, () => _monitor, () => Settings.BarHeight, bars.CloseShade);
        _bar = new(_hwnd);
        Apply();
        Show();
        Locate();
    }

    public void Apply()
    {
        if (_hwnd == 0) return;
        var s = Settings;
        _dpi = Fixed is not null ? VisualTreeHelper.GetDpi(this).DpiScaleX : DisplayInfo.ScaleOf(_monitor);
        (Width, Height) = (Wide, s.BarHeight);
        bool shared = _shared = _app.NotchMonitor.Device == Device;
        double side = shared ? (Wide - NotchSpace) / 2 : Wide / 2, shift = shared ? NotchRules.Offset(s.NotchOffset, Wide, NotchRules.Scale(s.ScalePercent, Wide) / 100.0) : 0;
        (_left.MaxWidth, _right.MaxWidth) = (Math.Max(120, side + shift - 6), Math.Max(120, side - shift - 6));
        _ = DressAsync();
        Locate();
    }

    private async Task DressAsync()
    {
        var s = Settings;
        var color = (Color)ColorConverter.ConvertFromString(s.BarColor switch { "" => Theme.IsLight ? "#FAFAFC" : "#121215", "aksen" => s.Accent, _ => s.BarColor });
        var glass = await _host.Glass.GetAsync(_monitor, s.BarMaterial == DockMaterial.Glass ? 70 : 0);
        var behind = glass is BitmapSource image ? await Painter.Run(() => TopColor(image)) : ((byte)0, (byte)0, (byte)0);
        bool dark = BarRules.NeedsDarkText((color.R, color.G, color.B), s.BarOpacity, behind);
        Theme.Fill(Resources, s, dark ? PartTheme.Light : PartTheme.Dark);
        _plate.Dress(s.BarMaterial == DockMaterial.Glass ? glass : null, color, dark, s.BarOpacity, 0, false);
        _plate.Move(new Rect(0, 0, Wide, s.BarHeight), new Rect(0, 0, Wide, _monitor.Height / _dpi));
        _left.Build(s.BarLeft, s.BarHeight);
        _right.Build(s.BarRight, s.BarHeight);
    }

    private static (byte, byte, byte) TopColor(BitmapSource image)
    {
        var pixels = Images.Pixels(image);
        int rows = Math.Max(1, image.PixelHeight / 24), count = rows * image.PixelWidth;
        long r = 0, g = 0, b = 0;
        for (int i = 0; i < count * 4; i += 4) { b += pixels[i]; g += pixels[i + 1]; r += pixels[i + 2]; }
        return ((byte)(r / count), (byte)(g / count), (byte)(b / count));
    }

    public void Refresh()
    {
        if (_full) return;
        _left.Refresh();
        _right.Refresh();
    }

    public void MoveTo(MonitorBounds monitor)
    {
        if (_monitor == monitor) return;
        _monitor = monitor;
        Apply();
    }

    public void CheckSpace()
    {
        if (_hwnd == 0 || Fixed is not null) return;
        bool full = _app.IsFullscreenOn(_monitor);
        if (full != _full) { _full = full; if (full) Hide(); else { Show(); Locate(); Refresh(); } }
        nint active = _host.Running.Active;
        _maximized = !Settings.BarAutoHide && Settings.BarHideMaximized && active != 0 && AppWindows.IsMaximized(active) &&
            _host.Running.Of(active)?.Windows.Any(w => w.Handle == active && w.Monitor == Device) == true;
        CheckEdge(DisplayInfo.Cursor());
    }

    internal void CheckEdge((int X, int Y) cursor)
    {
        if (_hwnd == 0 || Fixed is not null) return;
        bool sameScreen = cursor.X >= _monitor.Left && cursor.X < _monitor.Left + _monitor.Width;
        bool hold = _left.Current?.IsOpen == true || _right.Current?.IsOpen == true ||
            Owns?.HasPanelOn(Device) == true || _app.StartOnTop() == Device || (_shared && _app.KeepTopBar()) || (_hover.Revealed && TrayPanel.IsOpen);
        bool hide = (Settings.BarAutoHide || _maximized) && !_hover.Update(Environment.TickCount64,
            sameScreen ? (cursor.Y - _monitor.Top) / _dpi : -1, Settings.BarHeight, hold);
        if (_shared) _app.HideIdleNotch(hide && Settings.BarAutoHide);
        double y = hide ? -Settings.BarHeight - 1 : 0;
        if (hide == _hide && y == _destination) return;
        _destination = y;
        _hide = hide;
        _slide.Play(TranslateTransform.YProperty, y, hide ? 180 : 220, new CubicEase());
    }

    private void Locate(bool again = false)
    {
        if (_hwnd == 0) return;
        if (Fixed is { } at) { OverlayWindow.Move(_hwnd, at.X, at.Y); return; }
        int top = _monitor.Top;
        // Bila boleh menghilang, jendela maksimal harus bisa memakai tempatnya.
        if (Settings.BarAutoHide || Settings.BarHideMaximized) _bar!.Release();
        else top = _bar!.Reserve(true, _monitor, (int)Math.Round(Settings.BarHeight * _dpi), again).Top;
        OverlayWindow.Move(_hwnd, _monitor.Left, top);
        StayBehindNotch();
    }

    // Membuka panel bar ikut menaikkan bar, dan bar yang lebih depan akan menutupi notch.
    private void StayBehindNotch()
    {
        if (_hwnd == 0 || Fixed is not null) return;
        if (_app.NotchHandle() is not (var notch and not 0)) OverlayWindow.SetTopmost(_hwnd, true);
        else if (!OverlayWindow.IsAbove(notch, _hwnd)) OverlayWindow.PlaceBelow(_hwnd, notch);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Apply);
    }

    private const int OrderChanged = 0x0047; // WM_WINDOWPOSCHANGED
    private bool _ordering;

    private nint OnMessage(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message == OrderChanged && !_ordering)
        {
            _ordering = true;
            Dispatcher.BeginInvoke(() => { StayBehindNotch(); _ordering = false; });
        }
        if (message == AppBar.ExplorerStarted) { _bar!.Forget(); Dispatcher.BeginInvoke(() => Locate()); return 0; }
        if (message != AppBar.Message || w != 1 || _moving) return 0;
        _moving = true;
        Dispatcher.BeginInvoke(() => { Locate(true); _moving = false; });
        return 0;
    }

    protected override void OnClosed(EventArgs e)
    {
        _bar?.Release();
        _hwnd = 0;
        base.OnClosed(e);
    }
}
