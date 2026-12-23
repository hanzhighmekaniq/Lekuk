using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.App.Pages;
using Lekuk.Core;

namespace Lekuk.App.Ui;

/// <summary>Notch di dalam jendela biasa, untuk pengenalan. Bentuk, isi, dan cara membukanya sama dengan yang asli.</summary>
public sealed class NotchDemo : Grid
{
    private readonly AppServices _app;
    private readonly NotchShape _shape = new();
    private readonly IdleBar _idle = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid _closed = new() { IsHitTestVisible = false }, _open = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Opacity = 0, IsHitTestVisible = false };
    private readonly RectangleGeometry _openClip = new(), _closedClip = new();
    private readonly NotchController _controller = new();
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly DispatcherTimer _delay = new(DispatcherPriority.Input), _second = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly HomePage _page;
    private double _width;

    public NotchDemo(AppServices app)
    {
        _app = app;
        _app.Stats.Sample();
        (Height, VerticalAlignment) = (270, VerticalAlignment.Top);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Lekuk;component/Ui/Implicit.xaml", UriKind.Relative) });
        SetResourceReference(TextElement.ForegroundProperty, "Fg");
        SetResourceReference(TextElement.FontFamilyProperty, "TextFont");
        _page = new HomePage(app) { Margin = new Thickness(0, 36, 0, 0) };
        _closed.Children.Add(_idle);
        _open.Children.Add(_page);
        (_closed.Clip, _open.Clip) = (_closedClip, _openClip);
        Children.Add(_shape);
        Children.Add(_closed);
        Children.Add(_open);

        MouseEnter += (_, _) => { _controller.PointerEntered(_time.Elapsed); Arm(); };
        MouseLeave += (_, _) => { _controller.PointerLeft(_time.Elapsed); Arm(); };
        MouseLeftButtonUp += (_, _) => { _controller.Clicked(_time.Elapsed); Arm(); };
        _controller.OpenChanged += open =>
        {
            _open.IsHitTestVisible = open;
            Animate(NotchShape.ProgressProperty, open ? 1 : 0, open ? 420 : 280, open ? new BackEase { Amplitude = 0.28, EasingMode = EasingMode.EaseOut } : null);
        };
        _shape.GeometryChanged += Follow;
        SizeChanged += (_, _) => Follow();
        _delay.Tick += (_, _) => { _delay.Stop(); _controller.Tick(_time.Elapsed); Arm(); };
        _second.Tick += (_, _) => { _page.Refresh(); Update(); };
        Loaded += (_, _) => { _app.Settings.Changed += Apply; _second.Start(); Apply(); };
        Unloaded += (_, _) => { _app.Settings.Changed -= Apply; _second.Stop(); };
    }

    public string? Greeting { set { _idle.Greeting = value; Update(); } }

    /// <summary>Terbuka tanpa mouse, untuk memperlihatkan tampilannya.</summary>
    public bool IsOpen
    {
        set { if (value != _controller.IsPinned) _controller.TogglePin(); if (!value) _controller.ForceClose(); }
    }

    private void Apply()
    {
        var s = _app.Settings.Current;
        bool floating = s.Style == NotchStyle.Floating;
        _controller.Trigger = s.Trigger;
        _shape.Configure(floating, Theme.Surface, Theme.Grain);
        _shape.Margin = _closed.Margin = _open.Margin = new Thickness(0, floating ? s.TopMargin : 0, 0, 0);
        _idle.Height = s.ClosedHeight;
        (_shape.OpenWidth, _shape.OpenHeight) = (_open.Width, _open.Height) = (_page.PageSize.Width, _page.PageSize.Height);
        Animate(NotchShape.ClosedHeightProperty, s.ClosedHeight, 200);
        _page.Refresh();
        Update();
    }

    private void Update()
    {
        double width = _idle.Width = _idle.Update(_app, _app.Settings.Current.NotchMinimal ? ClosedLook.Minimal : ClosedLook.Full);
        if (width == _width) return;
        Animate(NotchShape.ClosedWidthProperty, width, _width == 0 ? 0 : 260);
        _width = width;
    }

    private void Follow()
    {
        double p = _shape.Progress;
        _closed.Opacity = Math.Clamp(1 - p * 4, 0, 1);
        _open.Opacity = Math.Clamp((p - 0.55) / 0.45, 0, 1);
        var size = _shape.Current;
        _closedClip.Rect = new Rect(Math.Max(0, (ActualWidth - size.Width) / 2), 0, size.Width, size.Height);
        if (_open.Width > 0) _openClip.Rect = new Rect((_open.Width - size.Width) / 2, 0, size.Width, size.Height);
    }

    private void Arm()
    {
        _delay.Stop();
        if (_controller.Due is not TimeSpan due) return;
        _delay.Interval = due > _time.Elapsed ? due - _time.Elapsed : TimeSpan.Zero;
        _delay.Start();
    }

    private void Animate(DependencyProperty property, double to, double milliseconds, IEasingFunction? easing = null)
    {
        var move = new DoubleAnimation(to, SystemParameters.ClientAreaAnimation ? TimeSpan.FromMilliseconds(milliseconds) : TimeSpan.Zero) { EasingFunction = easing ?? new CubicEase { EasingMode = EasingMode.EaseOut } };
        Timeline.SetDesiredFrameRate(move, _app.AnimationFps());
        _shape.BeginAnimation(property, move);
    }
}
