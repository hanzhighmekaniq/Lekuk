using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Panel seperti Pusat Kontrol atau pencarian yang turun dari balik bar atas di pojok kanan, seperti di ponsel. Bisa diklik, digulir, atau ditarik.</summary>
public sealed class ShadeWindow : Window
{
    /// <summary>Jarak panel dari tepi layar dan dari bar, dan tinggi baris navigasi notch yang tidak ada di sini.</summary>
    private const double Edge = 10, Below = 8, NavRow = 50, Tap = 5, Enough = 70;
    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut }, In = new CubicEase { EasingMode = EasingMode.EaseIn };

    private readonly AppServices _app;
    private readonly PageView _page;
    private readonly ScrollViewer _scroll;
    private readonly Border _card, _grip;
    private readonly TranslateTransform _slide = new();
    private nint _hwnd, _before;
    private MonitorBounds _monitor;
    private double _top, _hidden;
    private double? _grab;
    private int _turn;

    /// <param name="page">Membuat isinya; yang diberikan: cara menutup panel ini, dan cara memberi fokus ke kolom ketik di dalamnya.</param>
    public ShadeWindow(AppServices app, string title, Func<Action, Action<Control>, PageView> page)
    {
        _app = app;
        (Title, WindowStyle, AllowsTransparency, Background, ResizeMode) = (title, WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, UseLayoutRounding, WindowStartupLocation, Topmost) = (false, false, true, WindowStartupLocation.Manual, true);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
        Resources["KeyboardMode"] = true;
        SetResourceReference(FontFamilyProperty, "TextFont");
        SetResourceReference(ForegroundProperty, "Fg");

        _page = page(() => Dismiss(true), box => { if (Passive) return; Activate(); box.Focus(); });
        _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        var pill = new Border { Width = 40, Height = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        pill.SetResourceReference(Border.BackgroundProperty, "FgFaint");
        _grip = new Border { Child = pill, Height = 20, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var stack = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(_grip, System.Windows.Controls.Dock.Bottom);
        stack.Children.Add(_grip);
        stack.Children.Add(_scroll);
        _card = new Border { Child = stack, CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(1), Margin = new Thickness(Edge, Below, Edge, Edge), VerticalAlignment = VerticalAlignment.Top, RenderTransform = _slide }.Reads();
        _card.SetResourceReference(Border.BackgroundProperty, "Panel");
        _card.SetResourceReference(Border.BorderBrushProperty, "Track");
        // Tepi atas jendela tepat di bawah bar, jadi panel yang terpotong di sana terlihat keluar dari balik bar.
        Content = new Grid { ClipToBounds = true, Children = { _card } };

        _page.ResizeRequested += () => { if (IsVisible) Fit(); };
        _app.Tick += () => { if (IsVisible) _page.Refresh(); };
        _app.Foreground.Changed += hwnd => { if (IsOpen && !Passive && hwnd != _hwnd) Dismiss(false); };
        Deactivated += (_, _) => { if (!Passive) Dismiss(false); };
        SourceInitialized += (_, _) => Guard.Keep(this, () => Dismiss(true));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (!_page.OnEscape()) Dismiss(true);
        };
        _grip.MouseLeftButtonDown += (_, e) => { _grab = e.GetPosition(this).Y; _grip.CaptureMouse(); e.Handled = true; };
        _grip.MouseMove += (_, e) => { if (_grab is { } from) MoveTo(e.GetPosition(this).Y - from); };
        _grip.MouseLeftButtonUp += (_, e) =>
        {
            if (_grab is not { } from) return;
            double moved = e.GetPosition(this).Y - from;
            EndGrab();
            // Diketuk atau didorong ke atas: tutup. Hanya tersentuh sedikit: kembali.
            if (Math.Abs(moved) < Tap || moved < -Enough) Dismiss(true); else Slide(0, Out);
        };
        _grip.LostMouseCapture += (_, _) => { if (_grab is null) return; EndGrab(); if (IsOpen) Slide(0, Out); };
    }

    /// <summary>Digambar di luar layar tanpa mengambil fokus, untuk pemeriksa tampilan.</summary>
    internal bool Passive { get; init; }
    public PageView Page => _page;
    internal string Device => _monitor.Device;
    private double? _anchor;
    public void Anchor(double x)
    {
        _anchor = x;
        if (IsVisible) Fit();
    }
    internal double Offset => _slide.Y;
    public bool IsOpen { get; private set; }

    /// <param name="top">Tinggi bar atas di layar itu.</param>
    public void Toggle(MonitorBounds monitor, double top)
    {
        if (IsOpen) Dismiss(true); else Open(monitor, top);
    }

    public void Open(MonitorBounds monitor, double top)
    {
        if (IsOpen) return;
        Prepare(monitor, top);
        IsOpen = true;
        Slide(0, Out);
        if (Passive) return;
        // Dengan fokus di sini, klik di mana pun di luarnya menutup panel ini.
        Activate();
        OverlayWindow.Activate(_hwnd);
        _page.OnSelected();
    }

    /// <summary>Panel mengikuti mouse yang menarik bar ke bawah.</summary>
    public void Pull(MonitorBounds monitor, double top, double down)
    {
        if (IsOpen) return;
        Prepare(monitor, top);
        MoveTo(_hidden + down);
    }

    /// <summary>Tarikannya dilepas: terbuka penuh bila sudah cukup jauh, selain itu masuk lagi.</summary>
    public void LetGo(double down)
    {
        if (IsOpen || !IsVisible) return;
        if (down >= Enough) Open(_monitor, _top); else Leave();
    }

    /// <param name="handBack">Fokus kembali ke jendela yang tadi dipakai.</param>
    public void Dismiss(bool handBack)
    {
        if (!IsOpen) return;
        IsOpen = false;
        if (handBack && !Passive) AppWindows.HandBack(_before);
        Leave();
    }

    private void Leave() => Slide(_hidden, In, () =>
    {
        if (IsOpen) return;
        _page.SetShown(false);
        Hide();
    });

    private void Prepare(MonitorBounds monitor, double top)
    {
        bool same = IsVisible && _monitor == monitor && _top == top;
        if (same) return;
        _before = OverlayWindow.Foreground();
        (_monitor, _top) = (monitor, top);
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.SetToolWindow(_hwnd);
        Fit();
        MoveTo(_hidden);
        _page.SetShown(true);
        _page.Refresh();
        Show();
        Fit();
    }

    /// <summary>Panel mengikuti ikon pemicu dan tetap di dalam layar.</summary>
    private void Fit()
    {
        double dpi = Passive ? VisualTreeHelper.GetDpi(this).DpiScaleX : DisplayInfo.ScaleOf(_monitor);
        var size = _page.PageSize;
        (_page.Width, _page.Height) = (size.Width, size.Height - NavRow);
        double available = Math.Max(1, _monitor.Width / dpi - 2 * Edge - 2);
        double scale = Math.Min(_app.Settings.Current.CompactNotch ? 0.94 : 1, available / size.Width);
        if (_page.LayoutTransform is not ScaleTransform old || old.ScaleX != scale)
            _page.LayoutTransform = new ScaleTransform(scale, scale);
        _scroll.MaxHeight = Math.Max(120, _monitor.Height / dpi - _top - 90);
        _card.Width = Math.Ceiling(size.Width * scale) + 2;
        _card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        (Width, Height) = (_card.Width + 2 * Edge, _card.DesiredSize.Height);
        _hidden = -_card.DesiredSize.Height;
        if (!Passive)
        {
            double screen = _monitor.Width / dpi;
            double left = Math.Clamp((_anchor ?? screen) - Width / 2, 0, Math.Max(0, screen - Width));
            OverlayWindow.Move(_hwnd, _monitor.Left + (int)Math.Round(left * dpi), _monitor.Top + (int)Math.Round(_top * dpi));
        }
    }

    private void MoveTo(double y)
    {
        _turn++;
        _slide.BeginAnimation(TranslateTransform.YProperty, null);
        _slide.Y = Math.Clamp(y, _hidden, 0);
    }

    private void Slide(double to, IEasingFunction ease, Action? done = null)
    {
        int turn = ++_turn;
        _slide.Play(TranslateTransform.YProperty, to, to == 0 ? 320 : 200, ease, done: () => { if (turn == _turn) done?.Invoke(); });
    }

    private void EndGrab()
    {
        _grab = null;
        _grip.ReleaseMouseCapture();
    }
}
