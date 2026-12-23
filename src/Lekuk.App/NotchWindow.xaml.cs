using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.Core;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App;

public partial class NotchWindow : Window
{
    private static readonly CultureInfo Indonesian = CultureInfo.GetCultureInfo("id-ID");

    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly DispatcherTimer _delay = new(DispatcherPriority.Input);
    private readonly DispatcherTimer _second = new() { Interval = TimeSpan.FromSeconds(1) };
    private MonitorBounds _monitor;
    private PowerState _power;
    private int _displayHz;
    private nint _hwnd;
    private bool _hiddenForFullscreen;

    public NotchController Controller { get; } = new();

    /// <summary>Null berarti otomatis mengikuti monitor.</summary>
    public int? RequestedFps { get; set; }

    public int EffectiveFps => FrameRatePolicy.Resolve(RequestedFps, _displayHz, _power.BatterySaver);

    public NotchWindow()
    {
        InitializeComponent();

        Root.MouseEnter += (_, _) => { Controller.PointerEntered(_time.Elapsed); ArmDelay(); };
        Root.MouseLeave += (_, _) => { Controller.PointerLeft(_time.Elapsed); ArmDelay(); };
        Root.MouseLeftButtonUp += (_, _) =>
        {
            Controller.Clicked(_time.Elapsed);
            ArmDelay();
            UpdatePin();
        };
        Controller.OpenChanged += Animate;
        Shape.ProgressChanged += UpdateContentOpacity;
        _delay.Tick += (_, _) => { _delay.Stop(); Controller.Tick(_time.Elapsed); ArmDelay(); };
        _second.Tick += (_, _) => Refresh();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        OverlayWindow.MakeOverlay(_hwnd);
        Place();
        Refresh();
        _second.Start();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Place);
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _second.Stop();
        base.OnClosed(e);
    }

    /// <summary>Membuka dan menyematkan notch, misalnya saat aplikasi dijalankan lagi.</summary>
    public void Reveal()
    {
        if (!Controller.IsPinned) TogglePin();
    }

    public void TogglePin()
    {
        Controller.TogglePin();
        UpdatePin();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Place);

    private void Place()
    {
        _monitor = DisplayInfo.Primary();
        _displayHz = DisplayInfo.RefreshRate(_monitor.Device);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int x = _monitor.Left + (int)Math.Round((_monitor.Width - Width * scale) / 2);
        OverlayWindow.MoveTopmost(_hwnd, x, _monitor.Top);
    }

    private void ArmDelay()
    {
        _delay.Stop();
        if (Controller.Due is not TimeSpan due) return;
        var wait = due - _time.Elapsed;
        _delay.Interval = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        _delay.Start();
    }

    private void Animate(bool open)
    {
        // Tanpa From: arah bisa berbalik di tengah jalan tanpa lompatan.
        var animation = new DoubleAnimation
        {
            To = open ? 1 : 0,
            Duration = !SystemParameters.ClientAreaAnimation
                ? TimeSpan.Zero
                : TimeSpan.FromMilliseconds(open ? 420 : 280),
            EasingFunction = open
                ? new BackEase { Amplitude = 0.28, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Timeline.SetDesiredFrameRate(animation, EffectiveFps);
        Shape.BeginAnimation(NotchShape.ProgressProperty, animation);
    }

    private void UpdateContentOpacity()
    {
        double p = Shape.Progress;
        IdleContent.Opacity = Math.Clamp(1 - p * 4, 0, 1);
        OpenContent.Opacity = Math.Clamp((p - 0.55) / 0.45, 0, 1);
    }

    private void UpdatePin() =>
        PinLabel.Visibility = Controller.IsPinned ? Visibility.Visible : Visibility.Collapsed;

    private void Refresh()
    {
        var now = DateTime.Now;
        IdleClock.Text = OpenClock.Text = now.ToString("HH.mm", Indonesian);
        OpenDate.Text = now.ToString("dddd, d MMMM yyyy", Indonesian);

        _power = PowerInfo.Read();
        IdleBattery.Text = OpenBattery.Text = _power.Percent is int p ? $"{p}%" : "";
        OpenPower.Text = _power.PluggedIn ? "Terhubung ke listrik" : "Memakai baterai";

        bool hide = DisplayInfo.IsFullscreenAppActive(_monitor);
        if (hide && !_hiddenForFullscreen)
        {
            _hiddenForFullscreen = true;
            Controller.ForceClose();
            UpdatePin();
            Hide();
        }
        else if (!hide && _hiddenForFullscreen)
        {
            _hiddenForFullscreen = false;
            Show();
            Place();
        }
    }
}
