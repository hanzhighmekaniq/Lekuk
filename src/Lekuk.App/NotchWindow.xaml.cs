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
    private const double CanvasWidth = NotchRules.PanelWidth + 40, Bounce = 28, ThinHeight = 12, HeaderHeight = 50;
    private const int WheelSideways = 0x020E;
    private static readonly TimeSpan PeekTime = TimeSpan.FromSeconds(5);
    private static readonly IEasingFunction Smooth = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction Springy = new BackEase { Amplitude = 0.28, EasingMode = EasingMode.EaseOut };

    private readonly AppServices _app;
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly DispatcherTimer _delay = new(DispatcherPriority.Input);
    private readonly Dictionary<NotchPage, PageView> _views = [];
    private readonly RectangleGeometry _clip = new(), _closedClip = new();
    private readonly Glancer _glancer = new();
    private readonly SideScroll _navSlide;
    private ClosedLook _look = ClosedLook.Full;
    private bool _split, _navShown = true, _moved;
    private (int Cursor, double Offset)? _grab;
    private readonly ScaleTransform _grip = new(), _grow = new();
    private readonly NotchBack _back;
    internal NotchBack Glassy => _back;
    private readonly TranslateTransform _reveal = new();
    private double _panelScale = 1;
    private bool _tucked;
    private PageView? _view;
    private NotchPage _page;
    private NotchPage? _guest;
    private NotchPage[] _navPages = [];
    private MonitorBounds _monitor;
    private int _displayHz;
    private nint _hwnd, _previousWindow;
    private double _top, _scale = 1, _closedWidth, _closedHeight, _canvasHeight, _offset;
    private bool _alertSeen, _typing, _restoreAfterAlert, _showAll, _heldByPage;
    private readonly Queue<Alert> _alerts = new();
    private readonly DispatcherTimer _alertTimer = new();
    private Alert? _alert;
    /// <summary>Peringatan sebagai kartu yang menggantikan halaman; yang punya halaman sendiri tampil di sana.</summary>
    private bool HasCard => _alert is { Page: null };

    /// <summary>Digambar di luar layar, untuk pemeriksa tampilan: pengguna tidak terganggu dan layar penuh tidak menyembunyikannya.</summary>
    internal bool IsOffscreen { get; init; }
    /// <summary>Keadaan layar pengganti, untuk menggambar notch tipis dan minimal.</summary>
    internal NotchScene? Scene { get; set; }

    public NotchController Controller { get; } = new();
    public NotchPage CurrentPage => _page;

    /// <summary>Halaman saat notch dibuka: yang terakhir dipilih pengguna, bukan yang sempat tampil sendiri, misalnya karena mengintip atau pintasan.</summary>
    private NotchPage StartPage => _app.Settings.Current is { RememberLastPage: true } s ? s.LastPage : _app.Settings.Current.Pages[0];

    public int EffectiveFps => FrameRatePolicy.Resolve(_app.Settings.Current.Fps, _displayHz, _app.Stats.Power.BatterySaver);

    public NotchWindow(AppServices app)
    {
        _app = app;
        InitializeComponent();
        _back = new(app, Shape);
        _back.Ready += UpdateGlow;
        _app.Glass.Changed += () => { if (_app.Settings.Current.Backdrop == NotchBackdrop.Glass) { _back.Forget(); UpdateBack(); } };
        (OpenContent.RenderTransform, OpenContent.RenderTransformOrigin) = (_grow, new Point(0.5, 0));
        // Hanya isinya yang mengikuti arah baca; bentuk dan geraknya selalu simetris.
        foreach (var part in new FrameworkElement[] { Normal, AlertCard, OpenHud, ClosedHud }) part.Reads();
        OpenContent.Clip = _clip;
        ClosedPart.Clip = _closedClip;

        Root.MouseEnter += (_, _) => { _alertSeen = true; Controller.PointerEntered(_time.Elapsed); ArmDelay(); };
        Root.MouseLeave += (_, _) => { Controller.PointerLeft(_time.Elapsed); ArmDelay(); };
        Root.MouseLeftButtonUp += (_, e) =>
        {
            if (EndMove()) return;
            if (HasCard) { e.Handled = true; AlertCard.InvokeCard(); return; }
            Controller.Clicked(_time.Elapsed);
            ArmDelay();
            UpdatePin();
        };
        Root.RenderTransformOrigin = new Point(0.5, 0);
        Root.RenderTransform = new TransformGroup { Children = { _grip, _reveal } };
        _app.KeepTopBar = () => IsVisible && (Controller.IsOpen || Root.IsMouseOver || _grab is not null || _hudShown || Idle.IsGreeting || _alert is not null);
        _app.HideIdleNotch = HideIdle;
        Root.MouseLeftButtonDown += (_, e) => BeginMove(e);
        Root.MouseMove += (_, e) => ContinueMove(e);
        Root.LostMouseCapture += (_, _) => EndMove();
        TopRow.MouseEnter += (_, _) => ShowNav();
        TopRow.MouseLeave += (_, _) => ShowNav();
        TopRow.IsKeyboardFocusWithinChanged += (_, _) => ShowNav();
        Root.PreviewMouseLeftButtonDown += (_, e) => { if (FindTextBox(e.OriginalSource) is not null) BeginTyping(); };
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => EndTyping(false);
        NavScroll.ScrollChanged += (_, _) => FadeNavEdges();
        _navSlide = new SideScroll(NavScroll);
        Root.DragEnter += OnDrag;
        Root.DragOver += OnDrag;
        Root.DragLeave += (_, _) => { Controller.PointerLeft(_time.Elapsed); ArmDelay(); };
        Root.Drop += OnDrop;
        MoreButton.Click += (_, _) => ShowAll(!_showAll);
        MissedButton.Click += (_, _) => SelectPage(NotchPage.Notifications);
        PinButton.Click += (_, _) => TogglePin();
        SettingsButton.Click += (_, _) => _app.OpenSettings();

        Controller.OpenChanged += OnOpenChanged;
        Shape.GeometryChanged += OnGeometry;
        _delay.Tick += (_, _) => { _delay.Stop(); Controller.Tick(_time.Elapsed); ArmDelay(); };
        _app.Tick += OnTick;
        _app.Settings.Changed += ApplySettings;
        _app.ThemeChanged += ApplySettings;
        _app.FullscreenChanged += UpdateLook;
        _app.Media.Changed += UpdateIdle;
        _app.Ai.StateChanged += OnAiChanged;
        _app.Timers.Changed += UpdateIdle;
        _app.Tasks.Changed += UpdateIdle;
        _app.Water.Changed += UpdateIdle;
        _app.Passwords.Changed += UpdateIdle;
        _app.Updates.Changed += UpdateIdle;
        _app.Alerts.Raised += OnAlert;
        _app.Alerts.TodayChanged += () => { UpdateMissed(); UpdateIdle(); };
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

        _page = StartPage;
        ApplySettings();
        ShowPage(_page);
        UpdatePin();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        OverlayWindow.MakeOverlay(_hwnd);
        Guard.Keep(this, CloseNotch);
        HwndSource.FromHwnd(_hwnd)!.AddHook(OnMessage);
        Place();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    // Geseran dua jari ke samping di touchpad; WPF tidak meneruskannya sendiri.
    private nint OnMessage(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message != WheelSideways || !NavScroll.IsMouseOver) return 0;
        _navSlide.Wheel((short)(w >> 16));
        handled = true;
        return 0;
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

    /// <param name="pin">Tetap terbuka; selain itu notch hanya memperlihatkan diri sebentar, misalnya saat aplikasi dijalankan lagi.</param>
    public void Reveal(bool pin = true)
    {
        if (!pin) { Controller.Peek(_time.Elapsed, PeekTime); ArmDelay(); }
        else if (!Controller.IsPinned) TogglePin();
    }

    public void TogglePin()
    {
        Controller.TogglePin();
        UpdatePin();
    }

    /// <summary>Selama tur, notch dibuka atau ditutup menurut langkahnya, dan bagian yang dijelaskan diberi bingkai.</summary>
    internal async void ShowForTour(bool open, FrameworkElement? spot)
    {
        Spotlight.Show(false);
        if (open)
        {
            Controller.Peek(_time.Elapsed, TimeSpan.FromMinutes(10));
            Controller.SetHeld(true, _time.Elapsed);
        }
        else if (!Controller.IsPinned) Controller.ForceClose();
        if (spot is null) return;
        await Task.Delay(460);
        if (!Controller.IsOpen || !spot.IsVisible) return;
        var at = spot.TranslatePoint(default, Normal);
        (Spotlight.Width, Spotlight.Height, Spotlight.Margin) = (spot.ActualWidth + 8, spot.ActualHeight + 8, new Thickness(at.X - 4, at.Y - 4, 0, 0));
        Spotlight.Show(true);
        if (Motion.IsOn) Spotlight.Play(OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(620)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), FillBehavior = FillBehavior.Stop });
    }

    internal void EndTour()
    {
        Spotlight.Show(false);
        Controller.SetHeld(_heldByPage, _time.Elapsed);
        ArmDelay();
    }

    /// <summary>Titik tengah bawah notch dalam piksel layar, beserta skala layarnya.</summary>
    internal (double Center, double Bottom, double Dpi) Below()
    {
        double height = Controller.IsOpen ? OpenContent.Height * _panelScale : Shape.ClosedHeight;
        var point = Root.PointToScreen(new Point(CanvasWidth / 2, _top + height));
        return (point.X, point.Y, DisplayInfo.ScaleOf(_monitor));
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
        if (_alert is { Page: { } ringing } && ringing != page) CloseAlert();
        _guest = page;
        ShowPage(page);
        _view?.OnSelected();
        if (_app.Settings.Current.LastPage != page) _app.Settings.Update(s => s.LastPage = page);
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(ApplySettings); // skala otomatis ikut dihitung ulang

    private void ApplySettings()
    {
        var s = _app.Settings.Current;
        bool floating = s.Style == NotchStyle.Floating;
        _top = floating ? s.TopMargin : 0;
        _monitor = _app.NotchMonitor;
        _scale = NotchRules.Scale(s.ScalePercent, _monitor.Width / DisplayInfo.ScaleOf(_monitor)) / 100.0;
        if (_grab is null) _offset = s.NotchOffset;
        UpdateBack();
        UpdateGlow();
        ClosedHud.Height = BarTall;
        TopRow.Cursor = s.NotchLocked ? null : Cursors.SizeWE;
        Shape.Margin = ClosedPart.Margin = OpenContent.Margin = new Thickness(0, _top, 0, 0);
        Root.LayoutTransform = new ScaleTransform(_scale, _scale);
        _panelScale = s.CompactNotch ? 0.88 : 1;
        OpenContent.LayoutTransform = new ScaleTransform(_panelScale, _panelScale);
        if (_tucked) { _tucked = false; HideIdle(true); }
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
        if (_view is not null || HasCard) Resize();
        ShowNav();
        UpdateLook();
        TakeVolumeKeys();
        if (_hwnd != 0) Place();
        else UpdateIdle();
    }

    private void Place()
    {
        _monitor = _app.NotchMonitor;
        _displayHz = DisplayInfo.RefreshRate(_monitor.Device);
        Locate();
        UpdateIdle();
    }

    private void Locate()
    {
        // Skala layarnya, bukan skala jendela: saat pindah layar, jendelanya baru menyesuaikan sesudah dipindahkan.
        double dpi = IsOffscreen ? 1 : DisplayInfo.ScaleOf(_monitor), offset = NotchRules.Offset(_offset, _monitor.Width / dpi, _scale);
        int x = IsOffscreen ? -20000 : _monitor.Left + (int)Math.Round((_monitor.Width - Width * dpi) / 2 + offset * dpi);
        OverlayWindow.MoveTopmost(_hwnd, x, _monitor.Top);
        if (_app.Settings.Current.Backdrop == NotchBackdrop.Glass) UpdateBack();
    }

    private void UpdateBack()
    {
        double dpi = DisplayInfo.ScaleOf(_monitor);
        _back.Apply(_monitor, _scale, NotchRules.Offset(_offset, _monitor.Width / dpi, _scale));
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
        if (_app.Settings.Current.ThinOnSplit && !_app.IsFullscreen && !IsOffscreen)
        {
            var area = DisplayInfo.WorkAreas().FirstOrDefault(w => w.Device == _monitor.Device);
            _split = NotchRules.IsSplit([.. AppWindows.VisibleOn(_monitor.Device, 2).Select(r => (r.Left, r.Top, r.Width, r.Height))], (area.Left, area.Top, area.Width, area.Height));
        }
        else _split = false;
        UpdateLook();
        UpdateIdle();
        if (Controller.IsOpen) _view?.Refresh();
    }

    /// <summary>Menyegarkan sekarang juga, untuk pemeriksa tampilan.</summary>
    internal void TickNow() => OnTick();

    private double BarTall => NotchRules.ClosedHeight(_app.Settings.Current, _monitor.Device == DisplayInfo.Primary().Device, _scale);

    private void UpdateIdle()
    {
        var look = _look == ClosedLook.Hidden ? ClosedLook.Full : _look;
        double normal = BarTall, width = Idle.Width = Idle.Update(_app, look, Controller.IsOpen);
        double height = Idle.Height = look == ClosedLook.Thin && !Idle.IsGreeting ? ThinHeight : normal;
        if (_hudShown && ClosedHud.Visibility == Visibility.Visible) (width, height) = (_hudWidth, normal);
        UpdateGlow();
        int time = _closedWidth == 0 ? 0 : 260;
        if (_closedWidth != width) { _closedWidth = width; Animate(NotchShape.ClosedWidthProperty, width, time); }
        if (_closedHeight != height) { _closedHeight = height; Animate(NotchShape.ClosedHeightProperty, height, time); }
    }

    /// <summary>Selama liriknya tampil, latar notch mengikuti warna sampul lagunya.</summary>
    private void UpdateGlow()
    {
        var s = _app.Settings.Current;
        bool shown = Controller.IsOpen ? _page == NotchPage.Music && !HasCard && !_showAll && _app.Media.Current is not null : Idle.Sings;
        if (!s.LyricsGlow || !shown || _app.Media.CoverTone is not { } cover) { Shape.Glow(null); return; }
        var glow = Theme.Tone.Tinted(cover).Bottom;
        Shape.Glow(Color.FromArgb((byte)Math.Round(255 * _back.Tint * (s.Backdrop == NotchBackdrop.Glass ? 0.85 : 1)), glow.R, glow.G, glow.B));
    }

    /// <summary>Sapaan singkat setelah Lekuk dimulai.</summary>
    public async void Greet(string text)
    {
        await Task.Delay(500);
        if (!IsVisible || Controller.IsOpen) return;
        Idle.Greeting = text;
        UpdateIdle();
        await Task.Delay(2600);
        Idle.Greeting = null;
        UpdateIdle();
    }

    internal void OnAiChanged(AiSession session)
    {
        var s = _app.Settings.Current;
        // Dalam mode tenang statusnya cukup terlihat di bilah tertutup.
        if (!_app.Alerts.IsQuiet && (session.NeedsAttention ? s.PeekWhenAttention : session.State is AiState.Done or AiState.Failed && s.PeekWhenDone))
            Peek(NotchPage.Ai, PeekTime);
        UpdateIdle();
    }

    /// <summary>Menentukan bentuk notch tertutup menurut layar penuh, layar terbagi, dan intipan berkala.</summary>
    private void UpdateLook()
    {
        var s = _app.Settings.Current;
        var scene = Scene ?? (IsOffscreen ? default : new(_app.IsFullscreen, _app.IsFullscreenBrowser, _split, false));
        var still = NotchRules.Look(s, scene);
        bool before = _glancer.IsGlancing, glancing = _glancer.Update(DateTime.Now, NotchRules.GlanceEvery(s, still));
        // Notch biasa sudah memperlihatkan semua isinya, jadi yang diintip halaman pertamanya.
        if (glancing && !before && still == ClosedLook.Full) Peek(_navPages[0], NotchRules.GlanceTime);
        var look = NotchRules.Look(s, scene with { Glancing = glancing || scene.Glancing });
        if (look == _look) return;
        bool wasHidden = _look == ClosedLook.Hidden;
        _look = look;
        TakeVolumeKeys();
        if (look == ClosedLook.Hidden)
        {
            if (_alert is { } unseen && !_alertSeen) _app.Alerts.Miss(unseen);
            Controller.ForceClose();
            UpdatePin();
            Hide();
            return;
        }
        if (wasHidden) { if (!IsVisible) Show(); Place(); }
        UpdateIdle();
        Fade(Idle, 0, _hudShown ? 0 : 1);
    }

    private void HideIdle(bool hide)
    {
        if (IsOffscreen || hide == _tucked) return;
        _tucked = hide;
        _reveal.Play(TranslateTransform.YProperty, hide ? -(_top + Math.Max(64, _closedHeight) + 3) * _scale : 0,
            hide ? 180 : 245, hide ? Smooth : Motion.Spring);
    }

    private void BeginMove(MouseButtonEventArgs e)
    {
        if (HasCard) return;
        if (_app.Settings.Current.NotchLocked || Controller.IsOpen && e.GetPosition(OpenContent).Y > HeaderHeight) return;
        if (!Root.CaptureMouse()) return;
        double dpi = DisplayInfo.ScaleOf(_monitor);
        (_grab, _moved) = ((DisplayInfo.Cursor().X, NotchRules.Offset(_offset, _monitor.Width / dpi, _scale)), false);
    }

    private void ContinueMove(MouseEventArgs e)
    {
        if (_grab is not { } from) return;
        if (e.LeftButton != MouseButtonState.Pressed) { EndMove(); return; }
        int moved = DisplayInfo.Cursor().X - from.Cursor;
        if (!_moved && Math.Abs(moved) < 6) return;
        if (!_moved) Motion.Press(_grip, Controller.IsOpen ? 1.012 : 1.035, Controller.IsOpen ? 0.988 : 0.95);
        _moved = true;
        double dpi = DisplayInfo.ScaleOf(_monitor);
        _offset = NotchRules.Offset(from.Offset + moved / dpi, _monitor.Width / dpi, _scale);
        Locate();
    }

    /// <returns>Notch baru saja digeser, jadi lepasnya tombol mouse bukan klik.</returns>
    private bool EndMove()
    {
        if (_grab is null) return false;
        bool moved = _moved;
        (_grab, _moved) = (null, false);
        Root.ReleaseMouseCapture();
        if (moved)
        {
            Motion.Release(_grip);
            _app.Settings.Update(s => s.NotchOffset = (int)Math.Round(_offset));
        }
        return moved;
    }

    /// <summary>Ikon halaman selalu tampil, atau baru saat bagian atas notch ditunjuk; selain itu hanya judul halamannya.</summary>
    private void ShowNav()
    {
        bool show = !_app.Settings.Current.NavOnHover || TopRow.IsMouseOver || TopRow.IsKeyboardFocusWithin || _showAll;
        if (show == _navShown) return;
        _navShown = show;
        NavRow.IsHitTestVisible = show;
        Fade(NavRow, null, show ? 1 : 0);
        Fade(PageTitle, null, show ? 0 : 1);
    }

    // Saat notch disembunyikan, tombol volume dikembalikan supaya indikator Windows muncul lagi.
    private void TakeVolumeKeys()
    {
        var s = _app.Settings.Current;
        _app.System.TakeVolumeKeys(s.HudVolume && s.HudReplaceWindows && _look != ClosedLook.Hidden);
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
        if (open) HideIdle(false);
        OpenContent.IsHitTestVisible = open;
        if (open)
        {
            if (_restoreAfterAlert) ShowNormal();
            ShowPage(StartPage);
        }
        else
        {
            EndTyping(true);
            if (_showAll) ShowAll(false);
            _guest = null;
            _view?.SetShown(false);
            if (_alert is not null) CloseAlert();
        }
        UpdateGlow();
        Animate(NotchShape.ProgressProperty, open ? 1 : 0, open ? 420 : 280, open ? Springy : Smooth, done: () =>
        {
            if (open || Controller.IsOpen) return;
            // Dibuka lewat pintasan di atas aplikasi layar penuh: sembunyi lagi setelah dipakai.
            if (_look == ClosedLook.Hidden) Hide();
            if (_restoreAfterAlert) ShowNormal();
            if (_alerts.Count > 0) NextAlert();
        });
    }

    private void OnGeometry()
    {
        double p = Shape.Progress;
        ClosedPart.Opacity = Math.Clamp(1 - p * 4, 0, 1);
        _closedClip.Rect = new Rect(Math.Max(0, (CanvasWidth - Shape.Current.Width) / 2), 0, Shape.Current.Width, Shape.Current.Height);
        OpenContent.Opacity = Math.Clamp((p - 0.55) / 0.45, 0, 1);
        var size = Shape.Current;
        // Isinya ikut tumbuh dari tepi atas bersama bentuknya.
        double grown = Motion.IsOn ? 0.92 + 0.08 * Math.Clamp(p, 0, 1) : 1;
        _grow.ScaleX = _grow.ScaleY = grown;
        double w = size.Width / _panelScale / grown, h = size.Height / _panelScale / grown;
        _clip.Rect = new Rect((OpenContent.Width - w) / 2, 0, w, h);
    }

    private void ShowPage(NotchPage id)
    {
        if (!_navPages.Contains(id) && id != _guest) id = _navPages[0];
        if (_showAll) ShowAll(false);
        var next = View(id);
        if (_view != next)
        {
            int from = Array.IndexOf(_navPages, _page), to = Array.IndexOf(_navPages, id);
            bool slide = _view is not null && Shape.Progress > 0.5 && from >= 0 && to >= 0;
            if (_view is not null)
            {
                EndTyping(true);
                _view.SetShown(false);
                _view.Visibility = Visibility.Collapsed;
            }
            _view = next;
            next.Visibility = Visibility.Visible;
            if (Controller.IsOpen) next.Play(OpacityProperty, 1, 180, from: 0);
            // Halaman baru datang dari sisi ikonnya di baris navigasi.
            if (slide) ((TranslateTransform)next.RenderTransform).Play(TranslateTransform.XProperty, 0, 240, Smooth, from: to > from ? 28 : -28);
        }
        _page = id;
        PageTitle.Text = T(PageCatalog.Get(id).Title);
        foreach (RadioButton tab in Nav.Children) tab.IsChecked = (NotchPage)tab.Tag == id;
        next.SetShown(Controller.IsOpen && !HasCard);
        next.Refresh();
        UpdateGlow();
        UpdateMissed();
        Resize();
    }

    /// <summary>Lonceng di sebelah tombol sematkan selama ada pengingat yang belum sempat dilihat.</summary>
    private void UpdateMissed()
    {
        int missed = _app.Alerts.Missed;
        bool shown = missed > 0 && _page != NotchPage.Notifications;
        if (shown)
        {
            string label = T("{0} pengingat terlewat", missed);
            MissedButton.ToolTip = label;
            AutomationProperties.SetName(MissedButton, label);
        }
        if (shown == (MissedButton.Visibility == Visibility.Visible)) return;
        MissedButton.Show(shown);
        if (_view is not null) Resize();
    }

    /// <summary>Semua halaman sebagai ubin, saat ikonnya tidak muat di baris navigasi.</summary>
    private void ShowAll(bool show)
    {
        EndTyping(true);
        _showAll = show;
        ShowNav();
        AllPages.Show(show);
        PageHost.Show(!show);
        UpdateGlow();
        _view?.SetShown(!show && Controller.IsOpen && !HasCard);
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
            (tile.Width, tile.Height, tile.Padding) = (92, 72, new Thickness(0));
            AutomationProperties.SetName(tile, T(info.Title));
            AllPages.Children.Add(tile);
        }
        Resize();
    }

    private PageView View(NotchPage id)
    {
        if (_views.TryGetValue(id, out var view)) return view;
        view = PageCatalog.Get(id).Create(_app);
        (view.Visibility, view.RenderTransform) = (Visibility.Collapsed, new TranslateTransform());
        view.ResizeRequested += () => { if (_view == view) Resize(); };
        PageHost.Children.Add(view);
        return _views[id] = view;
    }

    private void Resize()
    {
        var size = HasCard || _restoreAfterAlert ? AlertCard.PageSize
            : _showAll ? new Size(NotchRules.PanelWidth, 78 + 74 * ((_navPages.Length + 6) / 7)) : _view!.PageSize;
        // Lebar tab yang baru harus tuntas sebelum jendelanya berubah ukuran: jendela langsung menata isinya, dan tab yang belum selesai dihitung akan terus memakai lebar lamanya.
        Nav.UpdateLayout();
        MoreButton.Show(_showAll || Nav.DesiredSize.Width > size.Width - 40 - 8 - (MissedButton.Visibility == Visibility.Visible ? 3 : 2) * 34);
        (OpenContent.Width, OpenContent.Height) = (size.Width, size.Height);
        // Selagi mulai terbuka, langsung pakai ukuran akhir agar hanya ada satu gerakan.
        bool instant = !Controller.IsOpen || Shape.Progress < 0.05;
        double height = size.Height * _panelScale;
        SetCanvas(instant ? height : Math.Max(_canvasHeight, height));
        Animate(NotchShape.OpenWidthProperty, size.Width * _panelScale, instant ? 0 : 240);
        Animate(NotchShape.OpenHeightProperty, height, instant ? 0 : 240,
            done: () => { if (OpenContent.Height * _panelScale == height) SetCanvas(height); });
        OnGeometry();
    }

    private void Animate(DependencyProperty property, double to, double milliseconds, IEasingFunction? easing = null, Action? done = null) =>
        Shape.Play(property, to, milliseconds, easing ?? Smooth, done: done);

    private void OnAlert(Alert alert)
    {
        if (!IsVisible) { _app.Alerts.Miss(alert); return; } // notch tersembunyi; ikon tray yang menampilkannya
        _alerts.Enqueue(alert);
        if (_alert is null) NextAlert();
    }

    private void NextAlert()
    {
        if (!_alerts.TryDequeue(out var alert)) return;
        (_alert, _alertSeen) = (alert, Root.IsMouseOver);
        _restoreAfterAlert = false;
        if (alert.Pulse) Pulse();
        EndTyping(true);
        if (alert.Page is { } page)
        {
            ShowNormal();
            Controller.Peek(_time.Elapsed, TimeSpan.FromMinutes(1));
            Controller.SetHeld(true, _time.Elapsed);
            _guest = page; // juga bila halamannya sedang tidak dipakai
            ShowPage(page);
            _view!.Announce(alert, FinishAlert);
        }
        else
        {
            _view?.SetShown(false);
            AlertCard.Show(alert, _app.Settings.Current.AlertStyle, FinishAlert);
            Normal.Visibility = Visibility.Collapsed;
            Controller.Peek(_time.Elapsed, TimeSpan.FromMinutes(1));
            Controller.SetHeld(true, _time.Elapsed);
            Resize();
        }
        _alertTimer.Interval = TimeSpan.FromSeconds(_app.Settings.Current.AlertDuration switch
        { AlertDuration.Short => 4, AlertDuration.Long => 15, _ => 8 } * (alert.Persistent ? 4 : 1));
        _alertTimer.Start();
    }

    internal void OnAlertTimeout()
    {
        // Jangan menghilang selagi pengguna membacanya.
        if (Root.IsMouseOver) { _alertTimer.Interval = TimeSpan.FromSeconds(1.5); return; }
        if (_alert is { } unseen && !_alertSeen) _app.Alerts.Miss(unseen);
        FinishAlert();
    }

    /// <summary>Tiga denyut pelan setelah notch selesai terbuka, supaya terlihat dari ujung mata.</summary>
    private void Pulse()
    {
        if (!Motion.IsOn) return;
        foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            _grip.Play(property, new DoubleAnimation(1, 1.03, TimeSpan.FromMilliseconds(300))
            {
                BeginTime = TimeSpan.FromMilliseconds(450), AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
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
        var closed = _alert;
        _alert = null;
        _alertTimer.Stop();
        _app.Alerts.Finished();
        if (closed?.Page is { } page) View(page).Announce(null, FinishAlert);
        else _restoreAfterAlert = true;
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
        if (!files || !Controller.IsOpen && !_app.Settings.Current.Pages.Contains(NotchPage.Shelf)) return;
        if (!Controller.IsOpen)
        {
            Controller.Peek(_time.Elapsed, TimeSpan.FromSeconds(20));
            ShowPage(NotchPage.Shelf);
        }
        // DragLeave juga dikirim setiap kali melewati batas elemen di dalam notch, jadi penutupan yang dijadwalkannya dibatalkan di sini.
        else Controller.PointerEntered(_time.Elapsed);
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
            tab.SetResourceReference(StyleProperty, "IslandTab");
            AutomationProperties.SetName(tab, title);
            tab.Checked += (_, _) =>
            {
                label.Visibility = Visibility.Visible;
                var lift = new ScaleTransform();
                content.RenderTransformOrigin = new Point(0.5, 0.5);
                content.RenderTransform = lift;
                lift.Play(ScaleTransform.ScaleXProperty, 1, 275, Motion.Spring, from: 0.9);
                lift.Play(ScaleTransform.ScaleYProperty, 1, 275, Motion.Spring, from: 0.9);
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
        CloseNotch();
    }

    private void CloseNotch()
    {
        EndTyping(true);
        Controller.ForceClose();
        UpdatePin();
    }

    private static Control? FindTextBox(object source)
    {
        for (var d = source as DependencyObject; d is Visual; d = VisualTreeHelper.GetParent(d))
            if (d is TextBoxBase or PasswordBox) return (Control)d;
        return null;
    }
}
