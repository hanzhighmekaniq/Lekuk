using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Effects;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Jajaran aplikasi di tepi kiri atau kanan satu layar.</summary>
public sealed class StageWindow : Window
{
    private const double CardWidth = 152, CardHeight = 96, Gap = 26, Side = 16, Wide = CardWidth + Side + 34;

    private static readonly Brush CloseBack = Frozen(Color.FromArgb(215, 12, 14, 21)), CloseOver = Frozen(Color.FromRgb(196, 43, 28));

    private readonly AppServices _app;
    private readonly DockHost _dock;
    private readonly StageHost _host;
    private readonly StackPanel _cards = new();
    private readonly ScrollViewer _scroll = new() { CanContentScroll = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private sealed record CardView(Button Button, Button Close, Border Face, TextBlock Caption, KnownApp App);
    private readonly Dictionary<nint, CardView> _views = [];
    private nint[] _handles = [];
    /// <summary>Kartu yang sedang menutup: masih terlihat, tetapi tidak lagi dihitung.</summary>
    private readonly HashSet<UIElement> _leaving = [];
    private HashSet<nint> _visible = [];
    private readonly Border _edge = new() { Width = 3, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) }, _area;
    private readonly TranslateTransform _slide = new();
    private MonitorBounds _monitor;
    private nint _hwnd;
    private double _dpi = 1;
    private bool _hidden, _full, _inside;
    private (bool Right, int Count, string Icons)? _layout;
    private nint _active;

    public StageWindow(AppServices app, DockHost dock, StageHost host, MonitorBounds monitor)
    {
        (_app, _dock, _host, _monitor) = (app, dock, host, monitor);
        (Title, WindowStyle, AllowsTransparency, Background, ResizeMode) = ("Stage Manager", WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, UseLayoutRounding, WindowStartupLocation, Topmost) = (false, false, true, WindowStartupLocation.Manual, true);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
        SetResourceReference(FontFamilyProperty, "TextFont");
        // Celah antar kartu ikut menangkap mouse supaya jajarannya tidak menutup saat mouse melintas.
        _scroll.Content = _cards;
        var glide = new SideScroll(_scroll, vertical: true, step: CardHeight + Gap);
        _scroll.ScrollChanged += (_, _) => RenewVisible();
        _area = new Border { Child = _scroll, Width = Wide, RenderTransform = _slide, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
        var surface = new Grid { Children = { _area, _edge } };
        Content = surface;
        surface.MouseWheel += (_, e) =>
        {
            if (e.Handled) return;
            glide.Wheel(-e.Delta);
            e.Handled = true;
        };
        MouseEnter += (_, _) => { _leave.Stop(); surface.Background = _edge.Background; _inside = true; Slide(false); RenewVisible(); };
        MouseLeave += (_, _) => _leave.Start();
        _leave.Tick += (_, _) => { _leave.Stop(); if (!IsMouseOver) { surface.Background = null; _inside = false; _visible.Clear(); CheckSpace(); } };
    }

    public string Device => _monitor.Device;
    internal (int X, int Y)? Fixed { get; init; }
    /// <summary>Kartunya tetap bergerak walau digambar di luar layar, untuk pemeriksa tampilan.</summary>
    internal bool Moves { get; init; }
    internal IEnumerable<UIElement> Cards => _cards.Children.Cast<UIElement>();
    private bool OnRight => _app.Settings.Current.StageSide == StageSide.Right;

    public void Open()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakeOverlay(_hwnd);
        Guard.Keep(this);
        Refresh();
        if (_handles.Length > 0) Show();
        Locate();
        CheckSpace();
    }

    public void MoveTo(MonitorBounds monitor)
    {
        if (_monitor == monitor) return;
        _monitor = monitor;
        Locate();
    }

    public void Refresh()
    {
        if (_hwnd == 0) return;
        var apps = _host.For(Device);
        var settings = _app.Settings.Current;
        var layout = (Right: OnRight, Count: settings.StageCount, Icons: settings.DockIconFolder);
        bool relocate = _layout != layout;
        if (_layout is { } old && (old.Right != layout.Right || old.Icons != layout.Icons))
        {
            _cards.Children.Clear();
            _leaving.Clear();
            _views.Clear();
        }
        _layout = layout;

        // Pergantian fokus dan judul tidak perlu membuat ulang ikon, efek, atau tombol.
        bool moved = apps.Count != _handles.Length, animate = _views.Count > 0 && IsVisible && !_hidden && (Fixed is null || Moves) && Motion.IsOn;
        if (moved) _handles = new nint[apps.Count];
        nint active = _dock.Running.Active;
        for (int i = 0; i < apps.Count; i++)
        {
            var app = apps[i];
            var window = app.Windows[0];
            nint handle = window.Handle;
            if (!_views.TryGetValue(handle, out var view) || view.App != app.App)
            {
                if (view is not null) _cards.Children.Remove(view.Button);
                _views[handle] = view = Card(app);
                _cards.Children.Insert(Slot(i), view.Button);
                if (animate) Enter(view.Button);
                moved = true;
            }
            else
            {
                if (Slot(i) is var slot && (slot >= _cards.Children.Count || _cards.Children[slot] != view.Button))
                {
                    _cards.Children.Remove(view.Button);
                    _cards.Children.Insert(Slot(i), view.Button);
                    moved = true;
                }
                if (view.Caption.Text != window.Title)
                {
                    view.Caption.Text = window.Title;
                    view.Button.ToolTip = window.Title;
                    AutomationProperties.SetName(view.Button, window.Title);
                }
                if ((handle == _active) != (handle == active))
                {
                    view.Face.BorderThickness = new Thickness(handle == active ? 2 : 1);
                    view.Face.SetResourceReference(Border.BorderBrushProperty, handle == active ? "Accent" : "Track");
                }
            }
            _handles[i] = handle;
        }
        _active = active;
        if (_views.Count != apps.Count) RemoveMissing(_handles.ToHashSet(), animate);
        if (IsVisible != (!_full && apps.Count > 0)) this.Show(!_full && apps.Count > 0);
        if (relocate) Locate();
        if (moved || relocate) RenewVisible();
    }

    /// <summary>Letak kartu ke-<paramref name="index"/> tanpa menghitung yang sedang menutup.</summary>
    private int Slot(int index)
    {
        int seen = 0;
        for (int i = 0; i < _cards.Children.Count; i++)
            if (!_leaving.Contains(_cards.Children[i]) && seen++ == index) return i;
        return _cards.Children.Count;
    }

    private static void Enter(FrameworkElement card)
    {
        var fold = new ScaleTransform(1, 1);
        card.LayoutTransform = fold;
        fold.Play(ScaleTransform.ScaleYProperty, 1, 240, new System.Windows.Media.Animation.CubicEase(), from: 0, done: () => { if (card.LayoutTransform == fold) card.LayoutTransform = Transform.Identity; });
        card.Play(OpacityProperty, 1, 240, from: 0);
    }

    private void Leave(FrameworkElement card)
    {
        var fold = new ScaleTransform(1, 1);
        (card.LayoutTransform, card.IsHitTestVisible) = (fold, false);
        _leaving.Add(card);
        card.Play(OpacityProperty, 0, 160);
        fold.Play(ScaleTransform.ScaleYProperty, 0, 220, new System.Windows.Media.Animation.CubicEase(), done: () => { _cards.Children.Remove(card); _leaving.Remove(card); });
    }

    private void RemoveMissing(HashSet<nint> remaining, bool animate)
    {
        foreach (var handle in _views.Keys.Where(h => !remaining.Contains(h)).ToArray())
        {
            if (animate) Leave(_views[handle].Button); else _cards.Children.Remove(_views[handle].Button);
            _views.Remove(handle);
            _visible.Remove(handle);
        }
    }

    private void RenewVisible()
    {
        if (Fixed is not null || !_inside || _scroll.ViewportHeight <= 0) return;
        int first = Math.Max(0, (int)(_scroll.VerticalOffset / (CardHeight + Gap)) - 1);
        int last = (int)Math.Ceiling((_scroll.VerticalOffset + _scroll.ViewportHeight) / (CardHeight + Gap)) + 1;
        var view = _handles.Skip(first).Take(last - first).ToHashSet();
        foreach (var handle in view.Except(_visible)) _ = _dock.Pictures.Take(handle);
        _visible = view;
    }

    internal void UpdatePicture(nint handle)
    {
        if (_views.TryGetValue(handle, out var view)) Paint(view.Face, handle, view.App.Name);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Locate);
    }

    public void Locate()
    {
        if (_hwnd == 0) return;
        _dpi = Fixed is not null ? VisualTreeHelper.GetDpi(this).DpiScaleX : DisplayInfo.ScaleOf(_monitor);
        var work = DisplayInfo.WorkAreas().FirstOrDefault(a => a.Device == Device);
        if (work.Scale == 0) work = new(Device, _monitor.Left, _monitor.Top, _monitor.Width, _monitor.Height, _dpi, false);
        (Width, Height) = (Wide, work.Height / _dpi);
        _area.MaxHeight = Math.Min(Height, _app.Settings.Current.StageCount * (CardHeight + Gap));
        _edge.Margin = new Thickness(0, 5, 0, 5);
        _area.HorizontalAlignment = _edge.HorizontalAlignment = OnRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        if (Fixed is { } at) { OverlayWindow.Move(_hwnd, at.X, at.Y); return; }
        int x = OnRight ? work.Left + work.Width - (int)Math.Round(Wide * _dpi) : work.Left;
        OverlayWindow.Move(_hwnd, x, work.Top + (int)Math.Max(0, (work.Height - Height * _dpi) / 2));
    }

    private CardView Card(RunningApp app)
    {
        var stack = new Grid { Width = CardWidth, Height = CardHeight };
        var window = app.Windows[0];
        var face = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Direction = 270, Opacity = 0.38, RenderingBias = RenderingBias.Performance } };
        face.SetResourceReference(Border.BorderBrushProperty, "Track");
        RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
        Paint(face, window.Handle, app.App.Name);
        if (_dock.Running.Active == window.Handle)
        {
            face.BorderThickness = new Thickness(2);
            face.SetResourceReference(Border.BorderBrushProperty, "Accent");
        }
        stack.Children.Add(face);
        var caption = Make.Text(window.Title, null, 11);
        caption.Foreground = Brushes.White;
        caption.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(new Border { Child = caption, Margin = new Thickness(2), Padding = new Thickness(32, 4, 6, 4),
            CornerRadius = new CornerRadius(0, 0, 7, 7), VerticalAlignment = VerticalAlignment.Bottom,
            Background = new SolidColorBrush(Color.FromArgb(200, 12, 14, 21)) });
        var icon = new Image { Width = 34, Height = 34, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-6, 0, -6, -12) };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        Load();
        stack.Children.Add(icon);

        // Gambar jendelanya bisa terang atau gelap, jadi tombolnya membawa latar sendiri.
        var close = Make.IconButton("\uE8BB", T("Tutup jendela ini"), () => _app.CloseWindows(window), true);
        (close.Width, close.Height, close.FontSize, close.Focusable, close.Foreground, close.Background) = (24, 24, 9, false, Brushes.White, CloseBack);
        (close.HorizontalAlignment, close.VerticalAlignment, close.Margin, close.Visibility) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 6, 6, 0), Visibility.Hidden);
        close.MouseEnter += (_, _) => close.Background = CloseOver;
        close.MouseLeave += (_, _) => close.Background = CloseBack;
        stack.Children.Add(close);

        var zoom = new ScaleTransform(0.97, 0.97);
        stack.RenderTransformOrigin = new Point(0.5, 0.5);
        stack.RenderTransform = zoom;
        var button = new Button { Content = stack, Focusable = false, Margin = new Thickness(OnRight ? 18 : Side, Gap / 2, OnRight ? Side : 18, Gap / 2), ToolTip = window.Title };
        button.Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        AutomationProperties.SetName(button, window.Title);
        button.MouseEnter += (_, _) => { Lean(1.03); close.Visibility = Visibility.Visible; };
        button.MouseLeave += (_, _) => { Lean(0.97); close.Visibility = Visibility.Hidden; };
        button.Click += (_, _) =>
        {
            AppWindows.Activate(window.Handle);
            _inside = false;
            ((Grid)Content).Background = null;
            _visible.Clear();
            CheckSpace();
        };
        button.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            var menu = new Flyout(this, 260);
            menu.Title(app.App.Name);
            menu.Item("\uE737", caption.Text, () => AppWindows.Activate(window.Handle));
            menu.Line();
            menu.Item("\uE8BB", T("Tutup jendela"), () => _app.CloseWindows(app.Windows));
            menu.Item("\uE713", T("Pengaturan Stage Manager"), () => _app.OpenSettings("Stage Manager"));
            menu.OpenAtMouse();
        };
        return new(button, close, face, caption, app.App);

        void Lean(double scale)
        {
            zoom.Play(ScaleTransform.ScaleXProperty, scale, 240, Motion.Spring);
            zoom.Play(ScaleTransform.ScaleYProperty, scale, 240, Motion.Spring);
        }

        async void Load() => icon.Source = await DockIcons.GetAsync(app.App.Target, app.App.Name, "", _app.Settings.Current.DockIconFolder, 68) ?? (app.App.Path.Length > 0 ? await IconLoader.GetAsync(app.App.Path, 68, true) : null);
    }

    private void Paint(Border face, nint handle, string name)
    {
        if (_host.Picture(handle) is { } picture)
        {
            face.Child = null;
            face.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        }
        else
        {
            // Belum pernah terlihat sejak Lekuk berjalan, misalnya jendela yang sudah diperkecil sejak awal.
            face.SetResourceReference(Border.BackgroundProperty, "Panel");
            var title = Make.Text(name, "Dim", 12);
            (title.TextWrapping, title.TextTrimming, title.Margin, title.TextAlignment, title.HorizontalAlignment) = (TextWrapping.Wrap, TextTrimming.CharacterEllipsis, new Thickness(12, 10, 12, 26), TextAlignment.Center, HorizontalAlignment.Center);
            face.Child = title;
        }
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    internal bool IsTucked => _hidden;
    internal (Button Card, Button Close) At(nint window) => (_views[window].Button, _views[window].Close);

    /// <summary>Jajarannya menyingkir bila ada jendela di tempatnya atau bila selalu disembunyikan, dan kembali saat mouse menyentuh tepi layar.</summary>
    public void CheckSpace()
    {
        bool tucks = _app.Settings.Current.StageAutoHide;
        if (_hwnd == 0) return;
        if (Fixed is not null) { Slide(!_inside && tucks); return; }
        bool full = _app.IsFullscreenOn(_monitor);
        if (full != _full) { _full = full; this.Show(!full && _handles.Length > 0); }
        if (!full) Slide(!_inside && (tucks || Covered()));
    }

    private bool Covered()
    {
        var (x, y) = OverlayWindow.Position(_hwnd);
        double top = (ActualHeight - _area.ActualHeight) / 2;
        var mine = new Rect(x, y + top * _dpi, Wide * _dpi, Math.Max(1, _area.ActualHeight * _dpi));
        return _dock.Running.Apps.SelectMany(a => a.Windows).Any(w => w.Monitor == Device && !AppWindows.IsMinimized(w.Handle) && AppWindows.Bounds(w.Handle) is var b && mine.IntersectsWith(new Rect(b.Left, b.Top, b.Width, b.Height)));
    }

    private void Slide(bool hide)
    {
        if (_hidden == hide) return;
        _hidden = hide;
        _area.IsHitTestVisible = !hide;
        double away = OnRight ? Wide : -Wide;
        _slide.Play(TranslateTransform.XProperty, hide ? away : 0, 220, new System.Windows.Media.Animation.CubicEase());
    }

    protected override void OnClosed(EventArgs e)
    {
        _leave.Stop();
        _hwnd = 0;
        base.OnClosed(e);
    }
}
