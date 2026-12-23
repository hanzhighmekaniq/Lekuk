using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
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
    private const double CanvasWidth = 620, CanvasHeight = 236;
    private static readonly CultureInfo Indonesian = CultureInfo.GetCultureInfo("id-ID");
    private static readonly Brush Red = Solid(Color.FromRgb(0xFF, 0x45, 0x3A)), Orange = Solid(Color.FromRgb(0xFF, 0x9F, 0x0A)),
        Green = Solid(Color.FromRgb(0x34, 0xC7, 0x59)), Blue = Solid(Color.FromRgb(0x0A, 0x84, 0xFF)), Gray = Solid(Color.FromRgb(0x8E, 0x8E, 0x93));
    private static readonly TimeSpan PeekTime = TimeSpan.FromSeconds(5), DoneInBar = TimeSpan.FromSeconds(10);

    private sealed record AiRow(string Project, string Detail, string Elapsed, string Tasks, Brush Color);

    private readonly SettingsService _settings;
    private readonly AiMonitor _ai;
    private List<AiRow> _rows = [];
    private readonly SystemLoad _load = new();
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly DispatcherTimer _delay = new(DispatcherPriority.Input);
    private readonly DispatcherTimer _second = new() { Interval = TimeSpan.FromSeconds(1) };
    private Brush _accent = Brushes.White, _track = Brushes.Gray;
    private MonitorBounds _monitor;
    private PowerState _power;
    private NotchPage _page;
    private int _displayHz;
    private nint _hwnd;
    private bool _hiddenForFullscreen;

    public NotchController Controller { get; } = new();

    public event Action? SettingsRequested;

    public int EffectiveFps =>
        FrameRatePolicy.Resolve(_settings.Current.Fps, _displayHz, _power.BatterySaver);

    public NotchWindow(SettingsService settings, AiMonitor ai)
    {
        _settings = settings;
        _ai = ai;
        InitializeComponent();

        Root.MouseEnter += (_, _) => { Controller.PointerEntered(_time.Elapsed); ArmDelay(); };
        Root.MouseLeave += (_, _) => { Controller.PointerLeft(_time.Elapsed); ArmDelay(); };
        Root.MouseLeftButtonUp += (_, _) =>
        {
            Controller.Clicked(_time.Elapsed);
            ArmDelay();
            UpdatePin();
        };
        HomeTab.Click += (_, _) => SelectPage(NotchPage.Home);
        AiTab.Click += (_, _) => SelectPage(NotchPage.Ai);
        AiConnect.Click += (_, _) => AiConnectDialog.Toggle(_ai, null);
        SystemTab.Click += (_, _) => SelectPage(NotchPage.System);
        PinButton.Click += (_, _) => TogglePin();
        SettingsButton.Click += (_, _) => SettingsRequested?.Invoke();
        FilesButton.Click += (_, _) => Launch("explorer.exe");
        CalculatorButton.Click += (_, _) => Launch("calc.exe");
        WindowsButton.Click += (_, _) => Launch("ms-settings:");

        Controller.OpenChanged += OnOpenChanged;
        Shape.ProgressChanged += UpdateContentOpacity;
        _delay.Tick += (_, _) => { _delay.Stop(); Controller.Tick(_time.Elapsed); ArmDelay(); };
        _second.Tick += (_, _) => Refresh();
        _settings.Changed += ApplySettings;
        _ai.StateChanged += OnAiChanged;
        _ai.ConnectionChanged += Refresh;

        _page = settings.Current.RememberLastPage ? settings.Current.LastPage : NotchPage.Home;
        ShowPage();
        ApplySettings();
        UpdatePin();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        OverlayWindow.MakeOverlay(_hwnd);
        Place();
        _second.Start();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Place);
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _settings.Changed -= ApplySettings;
        _ai.StateChanged -= OnAiChanged;
        _ai.ConnectionChanged -= Refresh;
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

    public void SelectPage(NotchPage page)
    {
        _page = page;
        ShowPage();
        if (_settings.Current.LastPage != page) _settings.Update(s => s.LastPage = page);
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Place);

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) Dispatcher.BeginInvoke(ApplySettings);
    }

    private void ApplySettings()
    {
        var s = _settings.Current;
        bool light = s.Theme == NotchTheme.Light || (s.Theme == NotchTheme.Windows && WindowsTheme.AppsUseLight());
        Resources["Fg"] = Solid(light ? Color.FromRgb(0x1C, 0x1C, 0x1E) : Color.FromRgb(0xF5, 0xF5, 0xF7));
        Resources["FgDim"] = Solid(light ? Color.FromRgb(0x5C, 0x5C, 0x63) : Color.FromRgb(0xB4, 0xB4, 0xBC));
        Resources["Hover"] = Solid(light ? Color.FromArgb(0x18, 0, 0, 0) : Color.FromArgb(0x24, 255, 255, 255));
        _track = Solid(light ? Color.FromArgb(0x22, 0, 0, 0) : Color.FromArgb(0x2C, 255, 255, 255));
        _accent = Solid((Color)ColorConverter.ConvertFromString(s.Accent));

        byte alpha = (byte)Math.Round(255 * s.OpacityPercent / 100.0);
        var fill = Solid(light ? Color.FromArgb(alpha, 0xF7, 0xF7, 0xF9) : Color.FromArgb(alpha, 0x08, 0x08, 0x0A));
        bool floating = s.Style == NotchStyle.Floating;
        double top = floating ? s.TopMargin : 0;
        Shape.Configure(s.ClosedHeight, floating, fill);
        IdleContent.Height = s.ClosedHeight;
        (OpenContent.Width, OpenContent.Height) = (NotchShape.OpenSize.Width, NotchShape.OpenSize.Height);
        Shape.Margin = IdleContent.Margin = OpenContent.Margin = new Thickness(0, top, 0, 0);

        double scale = s.ScalePercent / 100.0;
        (Root.Width, Root.Height) = (CanvasWidth, CanvasHeight + top);
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        (Width, Height) = (Root.Width * scale, Root.Height * scale);

        if (Controller.Trigger != s.Trigger)
        {
            Controller.ForceClose();
            Controller.Trigger = s.Trigger;
            UpdatePin();
        }
        if (_hwnd != 0) Place();
        else Refresh();
    }

    private void Place()
    {
        _monitor = DisplayInfo.Primary();
        _displayHz = DisplayInfo.RefreshRate(_monitor.Device);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int x = _monitor.Left + (int)Math.Round((_monitor.Width - Width * scale) / 2);
        OverlayWindow.MoveTopmost(_hwnd, x, _monitor.Top);
        Refresh();
    }

    private void OnAiChanged(AiSession session)
    {
        var s = _settings.Current;
        bool peek = session.NeedsAttention ? s.PeekWhenAttention
            : session.State is AiState.Done or AiState.Failed && s.PeekWhenDone;
        if (peek && !Controller.IsOpen && !_hiddenForFullscreen)
        {
            Controller.Peek(_time.Elapsed, PeekTime);
            _page = NotchPage.Ai;
            ShowPage();
            ArmDelay();
        }
        else Refresh();
    }

    private void ArmDelay()
    {
        _delay.Stop();
        if (Controller.Due is not TimeSpan due) return;
        var wait = due - _time.Elapsed;
        _delay.Interval = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        _delay.Start();
    }

    private void OnOpenChanged(bool open)
    {
        OpenContent.IsHitTestVisible = open;
        if (open)
        {
            if (!_settings.Current.RememberLastPage) _page = NotchPage.Home;
            ShowPage();
        }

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

    private void ShowPage()
    {
        foreach (var (page, tab, content) in new (NotchPage, FrameworkElement, FrameworkElement)[]
            { (NotchPage.Home, HomeTab, HomePage), (NotchPage.Ai, AiTab, AiPage), (NotchPage.System, SystemTab, SystemPage) })
        {
            bool active = page == _page;
            content.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            tab.SetResourceReference(ForegroundProperty, active ? "Fg" : "FgDim");
            tab.SetValue(FontWeightProperty, active ? FontWeights.SemiBold : FontWeights.Normal);
        }
        Refresh();
    }

    private void UpdatePin()
    {
        bool pinned = Controller.IsPinned;
        string label = pinned ? "Lepas sematan" : "Sematkan tetap terbuka";
        PinButton.Content = pinned ? "\uE77A" : "\uE718";
        PinButton.ToolTip = label;
        AutomationProperties.SetName(PinButton, label);
    }

    private void Refresh()
    {
        var s = _settings.Current;
        var now = DateTime.Now;
        _power = PowerInfo.Read();
        int? cpu = null;
        MemoryState? memory = null;
        if (Uses(IdleSlot.Cpu) || SystemPage.IsVisible) cpu = _load.SampleCpu() ?? _lastCpu;
        if (Uses(IdleSlot.Ram) || SystemPage.IsVisible) memory = SystemLoad.ReadMemory();
        _lastCpu = cpu;

        var snapshot = new SystemSnapshot(_power.Percent, cpu, memory?.Percent);
        IdleLeft.Text = IdleText.Format(s.LeftSlot, now, snapshot);
        IdleCenter.Text = IdleText.Format(s.CenterSlot, now, snapshot);
        IdleRight.Text = IdleText.Format(s.RightSlot, now, snapshot);
        HomeClock.Text = now.ToString("HH.mm", Indonesian);
        HomeDate.Text = now.ToString("dddd, d MMMM yyyy", Indonesian);

        var batteryBrush = _power is { Percent: <= 20, PluggedIn: false } ? Red : _accent;
        double battery = (_power.Percent ?? 0) / 100.0;
        bool showBolt = _power is { Percent: not null, PluggedIn: true } && s.RightSlot == IdleSlot.Battery;
        IdleBolt.Visibility = showBolt ? Visibility.Visible : Visibility.Collapsed;
        IdleBolt.Foreground = _accent;
        IdleRing.Visibility = s.Ring == StatusRing.Battery && _power.Percent is not null
            ? Visibility.Visible : Visibility.Collapsed;
        IdleRing.Set(battery, batteryBrush, _track);

        CpuRing.Set((cpu ?? 0) / 100.0, _accent, _track);
        CpuValue.Text = cpu is int c ? $"{c}%" : "…";
        RamRing.Set((memory?.Percent ?? 0) / 100.0, _accent, _track);
        RamValue.Text = memory is { } m ? $"{m.Percent}%" : "…";
        RamDetail.Text = memory is { } d
            ? string.Create(Indonesian, $"RAM {d.UsedGB:0.0}/{d.TotalGB:0} GB") : "RAM";
        BatteryRing.Set(battery, batteryBrush, _track);
        BatteryValue.Text = _power.Percent is int b ? $"{b}%" : "–";
        BatteryDetail.Text = _power.Percent is null ? "Tanpa baterai"
            : _power.PluggedIn ? "Terhubung listrik" : "Memakai baterai";

        RefreshAi();
        if (_hwnd != 0) UpdateFullscreen();

        bool Uses(IdleSlot slot) => s.LeftSlot == slot || s.CenterSlot == slot || s.RightSlot == slot;
    }

    private int? _lastCpu;

    private void RefreshAi()
    {
        var now = DateTimeOffset.Now;
        var s = _settings.Current;
        var sessions = _ai.Sessions.Ordered();

        // Di bilah tertutup hanya sesi terpenting; yang selesai tampil sebentar saja.
        var top = sessions.FirstOrDefault(x => x.NeedsAttention || x.State == AiState.Working
            || (x.State is AiState.Done or AiState.Failed && now - x.StateSince < DoneInBar));
        bool showAi = s.ShowAiInBar && top is not null;
        IdleAi.Visibility = showAi ? Visibility.Visible : Visibility.Collapsed;
        IdleCenter.Visibility = showAi ? Visibility.Collapsed : Visibility.Visible;
        if (showAi)
        {
            IdleAiDot.Fill = AiColor(top!.State);
            IdleAiText.Text = AiText.Short(top, now);
        }
        SetClosedWidth(showAi ? 304 : s.CenterSlot == IdleSlot.Empty ? 204 : 284);

        if (_page != NotchPage.Ai) return;
        var rows = sessions.Select(x => new AiRow(
            x.Project.Length > 0 ? x.Project : "Claude Code", AiText.Detail(x, now),
            x.State == AiState.Working ? AiText.Elapsed(now - x.TurnStarted) : AiText.Elapsed(now - x.StateSince) + " lalu",
            x.TasksTotal > 0 ? $"{x.TasksDone}/{x.TasksTotal} tugas" : "", AiColor(x.State))).ToList();
        if (!rows.SequenceEqual(_rows)) AiList.ItemsSource = _rows = rows;
        AiEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AiConnect.Visibility = _ai.Connection == AiConnection.NotConnected ? Visibility.Visible : Visibility.Collapsed;
        (AiEmptyTitle.Text, AiEmptyText.Text) = _ai.Connection switch
        {
            AiConnection.NotConnected => ("Pantau Claude Code dari sini", "Lihat sesi yang bekerja, butuh izin, atau sudah selesai."),
            AiConnection.PortBusy => ("Tidak bisa menerima status", $"Port {ClaudeHooks.Port} dipakai aplikasi lain. Tutup aplikasi itu, lalu buka ulang Lekuk."),
            _ => ("Belum ada sesi", "Sesi Claude Code muncul di sini begitu ada aktivitas."),
        };
    }

    private Brush AiColor(AiState state) => state switch
    {
        AiState.Working => Blue,
        AiState.NeedsPermission or AiState.NeedsReply => Orange,
        AiState.Done => Green,
        AiState.Failed => Red,
        _ => Gray,
    };

    private double _closedWidth;

    private void SetClosedWidth(double width)
    {
        if (_closedWidth == width) return;
        bool animate = _closedWidth > 0 && SystemParameters.ClientAreaAnimation;
        _closedWidth = IdleContent.Width = width;
        var animation = new DoubleAnimation(width, animate ? TimeSpan.FromMilliseconds(260) : TimeSpan.Zero)
        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Timeline.SetDesiredFrameRate(animation, EffectiveFps);
        Shape.BeginAnimation(NotchShape.ClosedWidthProperty, animation);
    }

    private void UpdateFullscreen()
    {
        bool hide = _settings.Current.HideOnFullscreen && DisplayInfo.IsFullscreenAppActive(_monitor);
        if (hide == _hiddenForFullscreen) return;
        _hiddenForFullscreen = hide;
        if (hide)
        {
            Controller.ForceClose();
            UpdatePin();
            Hide();
        }
        else
        {
            Show();
            Place();
        }
    }

    private void Launch(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception ex)
        {
            MessageBox.Show($"Tidak bisa membuka {target}.\n{ex.Message}", "Lekuk",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
