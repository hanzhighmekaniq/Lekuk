using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App;

public partial class NotchWindow : Window
{
    // Lebar kanvas tetap supaya jendela tidak bergeser saat halaman berganti; hanya tingginya yang mengikuti.
    private const double CanvasWidth = 820, Bounce = 28;
    private static readonly TimeSpan PeekTime = TimeSpan.FromSeconds(5);
    private static readonly IEasingFunction Smooth = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction Springy = new BackEase { Amplitude = 0.28, EasingMode = EasingMode.EaseOut };

    private readonly AppServices _app;
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly DispatcherTimer _delay = new(DispatcherPriority.Input);
    private readonly Dictionary<NotchPage, PageView> _views = [];
    private readonly RectangleGeometry _clip = new();
    private PageView? _view;
    private NotchPage _page;
    private NotchPage? _guest;
    private NotchPage[] _navPages = [];
    private MonitorBounds _monitor;
    private int _displayHz;
    private nint _hwnd, _previousWindow;
    private double _top, _scale = 1, _closedWidth, _canvasHeight;
    private bool _typing, _restoreAfterAlert, _showAll, _heldByPage;
    private readonly Queue<Alert> _alerts = new();
    private readonly DispatcherTimer _alertTimer = new();
    private Alert? _alert;

    /// <summary>Digambar di luar layar, untuk pemeriksa tampilan: pengguna tidak terganggu dan layar penuh tidak menyembunyikannya.</summary>
    internal bool IsOffscreen { get; init; }

    public NotchController Controller { get; } = new();
    public NotchPage CurrentPage => _page;

    public int EffectiveFps => FrameRatePolicy.Resolve(_app.Settings.Current.Fps, _displayHz, _app.Stats.Power.BatterySaver);

    public NotchWindow(AppServices app)
    {
        _app = app;
        InitializeComponent();
        OpenContent.Clip = _clip;

        Root.MouseEnter += (_, _) => { Controller.PointerEntered(_time.Elapsed); ArmDelay(); };
        Root.MouseLeave += (_, _) => { Controller.PointerLeft(_time.Elapsed); ArmDelay(); };
        Root.MouseLeftButtonUp += (_, _) => { Controller.Clicked(_time.Elapsed); ArmDelay(); UpdatePin(); };
        Root.PreviewMouseLeftButtonDown += (_, e) => { if (FindTextBox(e.OriginalSource) is not null) BeginTyping(); };
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => EndTyping(false);
        NavScroll.ScrollChanged += (_, _) => FadeNavEdges();
        NavScroll.PreviewMouseWheel += (_, e) => { NavScroll.ScrollToHorizontalOffset(NavScroll.HorizontalOffset - e.Delta); e.Handled = true; };
        Root.DragEnter += OnDrag;
        Root.DragOver += OnDrag;
        Root.DragLeave += (_, _) => { Controller.PointerLeft(_time.Elapsed); ArmDelay(); };
        Root.Drop += OnDrop;
        MoreButton.Click += (_, _) => ShowAll(!_showAll);
        PinButton.Click += (_, _) => TogglePin();
        SettingsButton.Click += (_, _) => _app.OpenSettings();

        Controller.OpenChanged += OnOpenChanged;
        Shape.GeometryChanged += OnGeometry;
        _delay.Tick += (_, _) => { _delay.Stop(); Controller.Tick(_time.Elapsed); ArmDelay(); };
        _app.Tick += OnTick;
        _app.Settings.Changed += ApplySettings;
        _app.ThemeChanged += ApplySettings;
        _app.FullscreenChanged += OnFullscreen;
        _app.Media.Changed += UpdateIdle;
        _app.Ai.StateChanged += OnAiChanged;
        _app.Timers.Changed += UpdateIdle;
        _app.Tasks.Changed += UpdateIdle;
        _app.Water.Changed += UpdateIdle;
        _app.Alerts.Raised += OnAlert;
        _app.PasteIntoPrevious = PasteIntoPrevious;
        _app.FocusField = box => { BeginTyping(); box.Focus(); };
        _app.HoldNotch = held =>
        {
            _heldByPage = held;
            if (!_typing && _alert is null) { Controller.SetHeld(held, _time.Elapsed); ArmDelay(); }
        };
        _app.AnimationFps = () => EffectiveFps;
        _app.NotchHandle = () => new WindowInteropHelper(this).Handle;
        _alertTimer.Tick += (_, _) => OnAlertTimeout();
        InitializeShortcuts();

        _page = app.Settings.Current.RememberLastPage ? app.Settings.Current.LastPage : app.Settings.Current.Pages[0];
        ApplySettings();
        ShowPage(_page);
        UpdatePin();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        OverlayWindow.MakeOverlay(_hwnd);
        Place();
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

    /// <summary>Membuka notch sebentar pada halaman tertentu tanpa merebut fokus.</summary>
    public void Peek(NotchPage page, TimeSpan duration)
    {
        if (Controller.IsOpen || _alert is not null || _app.IsFullscreen || !_app.Settings.Current.Pages.Contains(page)) return;
        Controller.Peek(_time.Elapsed, duration);
        ShowPage(page);
        ArmDelay();
    }

    public void SelectPage(NotchPage page)
    {
        _guest = page;
        ShowPage(page);
        _view?.OnSelected();
        if (_app.Settings.Current.LastPage != page) _app.Settings.Update(s => s.LastPage = page);
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Place);

    private void ApplySettings()
    {
        var s = _app.Settings.Current;
        bool floating = s.Style == NotchStyle.Floating;
        _top = floating ? s.TopMargin : 0;
        _scale = s.ScalePercent / 100.0;
        Shape.Configure(s.ClosedHeight, floating, Theme.Surface);
        Idle.Height = ClosedHud.Height = s.ClosedHeight;
        Shape.Margin = ClosedPart.Margin = OpenContent.Margin = new Thickness(0, _top, 0, 0);
        Root.LayoutTransform = new ScaleTransform(_scale, _scale);
        Root.Width = CanvasWidth;
        Width = CanvasWidth * _scale;
        double height = Math.Max(_canvasHeight, 208);
        _canvasHeight = 0;
        SetCanvas(height);

        if (!_navPages.SequenceEqual(s.Pages))
        {
            _navPages = s.Pages;
            BuildNav();
            if (_view is not null) ShowPage(_page);
        }
        if (Controller.Trigger != s.Trigger)
        {
            Controller.ForceClose();
            Controller.Trigger = s.Trigger;
            UpdatePin();
        }
        TakeVolumeKeys();
        if (_hwnd != 0) Place();
        else UpdateIdle();
    }

    private void Place()
    {
        _monitor = DisplayInfo.Primary();
        _displayHz = DisplayInfo.RefreshRate(_monitor.Device);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int x = IsOffscreen ? -20000 : _monitor.Left + (int)Math.Round((_monitor.Width - Width * dpi) / 2);
        OverlayWindow.MoveTopmost(_hwnd, x, _monitor.Top);
        UpdateIdle();
    }

    private void SetCanvas(double height)
    {
        if (_canvasHeight == height) return;
        _canvasHeight = height;
        Root.Height = _top + height + Bounce;
        Height = Root.Height * _scale;
    }

    private void OnTick()
    {
        UpdateIdle();
        if (Controller.IsOpen) _view?.Refresh();
    }

    private void UpdateIdle()
    {
        double width = Idle.Width = Idle.Update(_app);
        if (_hudShown && ClosedHud.IsVisible) width = _hudWidth;
        if (_closedWidth == width) return;
        bool first = _closedWidth == 0;
        _closedWidth = width;
        Animate(NotchShape.ClosedWidthProperty, width, first ? 0 : 260);
    }

    private void OnAiChanged(AiSession session)
    {
        var s = _app.Settings.Current;
        if (session.NeedsAttention ? s.PeekWhenAttention : session.State is AiState.Done or AiState.Failed && s.PeekWhenDone)
            Peek(NotchPage.Ai, PeekTime);
        UpdateIdle();
    }

    private void OnFullscreen()
    {
        if (IsOffscreen) return;
        TakeVolumeKeys();
        if (_app.IsFullscreen)
        {
            if (!_app.Settings.Current.HideOnFullscreen) return;
            Controller.ForceClose();
            UpdatePin();
            Hide();
        }
        else if (!IsVisible)
        {
            Show();
            Place();
        }
    }

    // Saat notch disembunyikan, tombol volume dikembalikan supaya indikator Windows muncul lagi.
    private void TakeVolumeKeys()
    {
        var s = _app.Settings.Current;
        _app.System.TakeVolumeKeys(s.HudVolume && s.HudReplaceWindows && !(_app.IsFullscreen && s.HideOnFullscreen));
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
            if (_restoreAfterAlert) ShowNormal();
            ShowPage(_app.Settings.Current.RememberLastPage ? _page : _app.Settings.Current.Pages[0]);
        }
        else
        {
            EndTyping(true);
            if (_showAll) ShowAll(false);
            _guest = null;
            _view?.SetShown(false);
            if (_alert is not null) CloseAlert();
        }
        Animate(NotchShape.ProgressProperty, open ? 1 : 0, open ? 420 : 280, open ? Springy : Smooth, done: () =>
        {
            if (open || Controller.IsOpen) return;
            if (_restoreAfterAlert) ShowNormal();
            if (_alerts.Count > 0) NextAlert();
        });
    }

    private void OnGeometry()
    {
        double p = Shape.Progress;
        ClosedPart.Opacity = Math.Clamp(1 - p * 4, 0, 1);
        OpenContent.Opacity = Math.Clamp((p - 0.55) / 0.45, 0, 1);
        var size = Shape.Current;
        _clip.Rect = new Rect((OpenContent.Width - size.Width) / 2, 0, size.Width, size.Height);
    }

    private void ShowPage(NotchPage id)
    {
        if (!_navPages.Contains(id) && id != _guest) id = _navPages[0];
        if (_showAll) ShowAll(false);
        var next = View(id);
        if (_view != next)
        {
            if (_view is not null)
            {
                EndTyping(true);
                _view.SetShown(false);
                _view.Visibility = Visibility.Collapsed;
            }
            _view = next;
            next.Visibility = Visibility.Visible;
            if (Controller.IsOpen && SystemParameters.ClientAreaAnimation)
                next.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        }
        _page = id;
        foreach (RadioButton tab in Nav.Children) tab.IsChecked = (NotchPage)tab.Tag == id;
        next.SetShown(Controller.IsOpen && _alert is null);
        next.Refresh();
        Resize();
    }

    /// <summary>Semua halaman sebagai ubin, saat ikonnya tidak muat di baris navigasi.</summary>
    private void ShowAll(bool show)
    {
        EndTyping(true);
        _showAll = show;
        AllPages.Show(show);
        PageHost.Show(!show);
        _view?.SetShown(!show && Controller.IsOpen && _alert is null);
        if (!show) { Resize(); return; }
        AllPages.Children.Clear();
        foreach (var id in _navPages)
        {
            var info = PageCatalog.Get(id);
            var content = new StackPanel();
            content.Children.Add(Make.Glyph(info.Icon, 20));
            var name = Make.Text(T(info.Title), null, 12.5);
            (name.HorizontalAlignment, name.Margin) = (HorizontalAlignment.Center, new Thickness(0, 9, 0, 0));
            content.Children.Add(name);
            var tile = Make.Clickable(content, () => { ShowAll(false); SelectPage(id); });
            (tile.Width, tile.Height, tile.Padding) = (84, 72, new Thickness(0));
            AutomationProperties.SetName(tile, T(info.Title));
            AllPages.Children.Add(tile);
        }
        Resize();
    }

    private PageView View(NotchPage id)
    {
        if (_views.TryGetValue(id, out var view)) return view;
        view = PageCatalog.Get(id).Create(_app);
        view.Visibility = Visibility.Collapsed;
        view.ResizeRequested += () => { if (_view == view) Resize(); };
        PageHost.Children.Add(view);
        return _views[id] = view;
    }

    private void Resize()
    {
        var size = _alert is not null || _restoreAfterAlert ? AlertCard.PageSize
            : _showAll ? new Size(560, 78 + 74 * ((_navPages.Length + 5) / 6)) : _view!.PageSize;
        Nav.Measure(new Size(double.PositiveInfinity, 40));
        MoreButton.Show(_showAll || Nav.DesiredSize.Width > size.Width - 40 - 8 - 2 * 34);
        (OpenContent.Width, OpenContent.Height) = (size.Width, size.Height);
        // Selagi mulai terbuka, langsung pakai ukuran akhir agar hanya ada satu gerakan.
        bool instant = !Controller.IsOpen || Shape.Progress < 0.05;
        SetCanvas(instant ? size.Height : Math.Max(_canvasHeight, size.Height));
        Animate(NotchShape.OpenWidthProperty, size.Width, instant ? 0 : 240);
        Animate(NotchShape.OpenHeightProperty, size.Height, instant ? 0 : 240,
            done: () => { if (OpenContent.Height == size.Height) SetCanvas(size.Height); });
        OnGeometry();
    }

    private void Animate(DependencyProperty property, double to, double milliseconds, IEasingFunction? easing = null, Action? done = null)
    {
        var animation = new DoubleAnimation
        {
            // Tanpa From: arah bisa berbalik di tengah jalan tanpa lompatan.
            To = to,
            Duration = SystemParameters.ClientAreaAnimation ? TimeSpan.FromMilliseconds(milliseconds) : TimeSpan.Zero,
            EasingFunction = easing ?? Smooth,
        };
        Timeline.SetDesiredFrameRate(animation, EffectiveFps);
        if (done is not null) animation.Completed += (_, _) => done();
        Shape.BeginAnimation(property, animation);
    }

    private void OnAlert(Alert alert)
    {
        if (!IsVisible) return; // notch tersembunyi; ikon tray yang menampilkannya
        _alerts.Enqueue(alert);
        if (_alert is null) NextAlert();
    }

    private void NextAlert()
    {
        if (!_alerts.TryDequeue(out var alert)) return;
        _alert = alert;
        _restoreAfterAlert = false;
        EndTyping(true);
        _view?.SetShown(false);
        AlertCard.Show(alert, _app.Settings.Current.AlertStyle, FinishAlert);
        Normal.Visibility = Visibility.Collapsed;
        Controller.Peek(_time.Elapsed, TimeSpan.FromMinutes(1));
        Controller.SetHeld(true, _time.Elapsed);
        Resize();
        _alertTimer.Interval = TimeSpan.FromSeconds(_app.Settings.Current.AlertDuration switch
        { AlertDuration.Short => 4, AlertDuration.Long => 15, _ => 8 } * (alert.Persistent ? 4 : 1));
        _alertTimer.Start();
    }

    private void OnAlertTimeout()
    {
        // Jangan menghilang selagi pengguna membacanya.
        if (Root.IsMouseOver) { _alertTimer.Interval = TimeSpan.FromSeconds(1.5); return; }
        FinishAlert();
    }

    private void FinishAlert()
    {
        if (_alert is null) return;
        if (_alerts.Count > 0) { CloseAlert(); NextAlert(); return; }
        CloseAlert();
        if (Controller.IsPinned || Root.IsMouseOver)
        {
            ShowNormal();
            _view?.SetShown(true);
            _view?.Refresh();
            Resize();
        }
        else Controller.ForceClose();
    }

    private void CloseAlert()
    {
        _alert = null;
        _alertTimer.Stop();
        _app.Alerts.Finished();
        _restoreAfterAlert = true;
        Controller.SetHeld(_heldByPage, _time.Elapsed);
    }

    private void ShowNormal()
    {
        _restoreAfterAlert = false;
        AlertCard.Visibility = Visibility.Collapsed;
        Normal.Visibility = Visibility.Visible;
        if (!Controller.IsOpen) Resize();
    }

    private void OnDrag(object sender, DragEventArgs e)
    {
        bool files = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = files ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
        if (!files || Controller.IsOpen || !_app.Settings.Current.Pages.Contains(NotchPage.Shelf)) return;
        Controller.Peek(_time.Elapsed, TimeSpan.FromSeconds(20));
        ShowPage(NotchPage.Shelf);
        ArmDelay();
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) _app.Shelf.AddFiles(paths);
        Controller.PointerEntered(_time.Elapsed);
    }

    private async void PasteIntoPrevious()
    {
        EndTyping(true);
        await Task.Delay(120);
        InputSender.Paste();
    }

    private void BuildNav()
    {
        Nav.Children.Clear();
        foreach (var id in _navPages)
        {
            var info = PageCatalog.Get(id);
            string title = T(info.Title);
            var icon = new TextBlock { Text = info.Icon };
            icon.SetResourceReference(StyleProperty, "Icon");
            var label = new TextBlock { Text = title, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            var content = new StackPanel { Orientation = Orientation.Horizontal, Height = 20 };
            content.Children.Add(icon);
            content.Children.Add(label);
            var tab = new RadioButton { Content = content, Tag = id, Padding = new Thickness(9, 5, 9, 5), ToolTip = title };
            tab.SetResourceReference(StyleProperty, "Chip");
            AutomationProperties.SetName(tab, title);
            tab.Checked += (_, _) =>
            {
                label.Visibility = Visibility.Visible;
                // Setelah labelnya punya ukuran; sisakan tempat di kedua sisi supaya tidak ikut memudar di tepi.
                Dispatcher.BeginInvoke(() => tab.BringIntoView(new Rect(-44, 0, tab.ActualWidth + 88, 1)), DispatcherPriority.Loaded);
                if (_page != id) SelectPage(id);
            };
            tab.Unchecked += (_, _) => label.Visibility = Visibility.Collapsed;
            Nav.Children.Add(tab);
        }
    }

    /// <summary>Ikon yang terpotong di tepi memudar, sebagai tanda baris ini bisa digulir.</summary>
    private void FadeNavEdges()
    {
        bool left = NavScroll.HorizontalOffset > 1, right = NavScroll.HorizontalOffset < NavScroll.ScrollableWidth - 1;
        if (!left && !right) { NavScroll.OpacityMask = null; return; }
        double edge = Math.Min(0.4, 34 / Math.Max(1, NavScroll.ActualWidth));
        NavScroll.OpacityMask = new LinearGradientBrush(
            [new(left ? Colors.Transparent : Colors.Black, 0), new(Colors.Black, edge), new(Colors.Black, 1 - edge), new(right ? Colors.Transparent : Colors.Black, 1)], 0);
    }

    private void UpdatePin()
    {
        bool pinned = Controller.IsPinned;
        string label = pinned ? T("Lepas sematan") : T("Sematkan tetap terbuka");
        PinButton.Content = pinned ? "\uE77A" : "\uE718";
        PinButton.ToolTip = label;
        AutomationProperties.SetName(PinButton, label);
    }

    // Overlay biasanya tidak merebut fokus; saat mengetik, untuk sementara boleh.
    private void BeginTyping()
    {
        if (_typing) return;
        _typing = true;
        _previousWindow = OverlayWindow.Foreground();
        OverlayWindow.SetActivatable(_hwnd, true);
        Activate();
        Controller.SetHeld(true, _time.Elapsed);
    }

    private void EndTyping(bool restore)
    {
        if (!_typing) return;
        _typing = false;
        Keyboard.ClearFocus();
        Application.Current.Resources["KeyboardMode"] = false;
        OverlayWindow.SetActivatable(_hwnd, false);
        if (restore && IsActive) OverlayWindow.Activate(_previousWindow);
        Controller.SetHeld(_heldByPage, _time.Elapsed);
        ArmDelay();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (_showAll) { ShowAll(false); return; }
        if (_view?.OnEscape() == true) return;
        EndTyping(true);
        Controller.ForceClose();
        UpdatePin();
    }

    private static TextBoxBase? FindTextBox(object source)
    {
        for (var d = source as DependencyObject; d is Visual; d = VisualTreeHelper.GetParent(d))
            if (d is TextBoxBase box) return box;
        return null;
    }
}
