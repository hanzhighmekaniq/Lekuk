using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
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

    private readonly AppServices _app;
    private readonly DockHost _dock;
    private readonly StageHost _host;
    private readonly StackPanel _cards = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _edge = new() { Width = 2, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) }, _area;
    private readonly TranslateTransform _slide = new();
    private MonitorBounds _monitor;
    private nint _hwnd;
    private double _dpi = 1;
    private bool _hidden, _full, _inside;
    private string _shown = "";

    public StageWindow(AppServices app, DockHost dock, StageHost host, MonitorBounds monitor)
    {
        (_app, _dock, _host, _monitor) = (app, dock, host, monitor);
        (Title, WindowStyle, AllowsTransparency, Background, ResizeMode) = ("Stage Manager", WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, UseLayoutRounding, WindowStartupLocation, Topmost) = (false, false, true, WindowStartupLocation.Manual, true);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Lekuk;component/Ui/Implicit.xaml", UriKind.Relative) });
        SetResourceReference(FontFamilyProperty, "TextFont");
        // Celah antar kartu ikut menangkap mouse supaya jajarannya tidak menutup saat mouse melintas.
        _area = new Border { Child = _cards, RenderTransform = _slide, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 24, 0, 24), Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
        Content = new Grid { Children = { _area, _edge } };
        MouseEnter += (_, _) => { _inside = true; if (_hidden) { _host.Renew(Device); Slide(false); } };
        MouseLeave += (_, _) => { _inside = false; CheckSpace(); };
    }

    public string Device => _monitor.Device;
    internal (int X, int Y)? Fixed { get; init; }
    private bool OnRight => _app.Settings.Current.StageSide == StageSide.Right;

    public void Open()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakeOverlay(_hwnd);
        Refresh();
        Show();
        Locate();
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
        string look = OnRight + "|" + string.Join('|', apps.Select(a => $"{a.App.Target},{string.Join(',', a.Windows.Take(2).Select(w => $"{w.Handle}:{_host.Picture(w.Handle)?.GetHashCode()}"))},{a.Windows.Length}"));
        if (look == _shown) return;
        _shown = look;
        _cards.Children.Clear();
        foreach (var app in apps) _cards.Children.Add(Card(app));
        this.Show(_hwnd != 0 && !_full && apps.Count > 0);
        Locate();
    }

    private void Locate()
    {
        if (_hwnd == 0) return;
        _dpi = Fixed is not null ? VisualTreeHelper.GetDpi(this).DpiScaleX : DisplayInfo.ScaleOf(_monitor);
        var work = DisplayInfo.WorkAreas().FirstOrDefault(a => a.Device == Device);
        if (work.Scale == 0) work = new(Device, _monitor.Left, _monitor.Top, _monitor.Width, _monitor.Height, _dpi, false);
        double tall = _app.Settings.Current.StageCount * (CardHeight + Gap) + 70;
        (Width, Height) = (Wide, Math.Min(tall, work.Height / _dpi));
        _area.HorizontalAlignment = _edge.HorizontalAlignment = OnRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        if (Fixed is { } at) { OverlayWindow.Move(_hwnd, at.X, at.Y); return; }
        int x = OnRight ? work.Left + work.Width - (int)Math.Round(Wide * _dpi) : work.Left;
        OverlayWindow.Move(_hwnd, x, work.Top + (int)Math.Max(0, (work.Height - Height * _dpi) / 2));
    }

    private FrameworkElement Card(RunningApp app)
    {
        var stack = new Grid { Width = CardWidth, Height = CardHeight };
        // Jendela kedua mengintip di belakang, tanda ada lebih dari satu.
        if (app.Windows.Length > 1) stack.Children.Add(Face(app.Windows[1], new Thickness(OnRight ? -9 : 9, -9, OnRight ? 9 : -9, 9), 0.75));
        stack.Children.Add(Face(app.Windows[0], default, 1));
        var icon = new Image { Width = 34, Height = 34, HorizontalAlignment = OnRight ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-6, 0, -6, -12) };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        Load();
        stack.Children.Add(icon);

        var (skew, zoom) = (new SkewTransform(0, OnRight ? -5 : 5), new ScaleTransform(0.94, 0.94));
        stack.RenderTransformOrigin = new Point(0.5, 0.5);
        stack.RenderTransform = new TransformGroup { Children = { skew, zoom } };
        var button = new Button { Content = stack, Focusable = false, Margin = new Thickness(OnRight ? 18 : Side, Gap / 2, OnRight ? Side : 18, Gap / 2), ToolTip = app.Windows.Length == 1 ? app.Windows[0].Title : $"{app.App.Name}, {T("{0} jendela", app.Windows.Length)}" };
        button.Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        AutomationProperties.SetName(button, app.App.Name);
        button.MouseEnter += (_, _) => Lean(0, 1.04);
        button.MouseLeave += (_, _) => Lean(OnRight ? -5 : 5, 0.94);
        button.Click += (_, _) => { AppWindows.Activate((app.Windows.FirstOrDefault(w => !AppWindows.IsMinimized(w.Handle)) ?? app.Windows[0]).Handle); _inside = false; };
        button.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            var menu = new Flyout(this, 260);
            menu.Title(app.App.Name);
            foreach (var w in app.Windows.Take(8)) menu.Item("\uE737", w.Title, () => AppWindows.Activate(w.Handle));
            menu.Line();
            menu.Item("\uE8BB", T("Tutup semua jendela"), () => { foreach (var w in app.Windows) AppWindows.Close(w.Handle); });
            menu.Item("\uE713", T("Pengaturan Stage Manager"), () => _app.OpenSettings("Stage Manager"));
            menu.OpenAtMouse();
        };
        return button;

        void Lean(double angle, double scale)
        {
            var time = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 170 : 1);
            var ease = new CubicEase();
            skew.BeginAnimation(SkewTransform.AngleYProperty, new DoubleAnimation(angle, time) { EasingFunction = ease });
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, time) { EasingFunction = ease });
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, time) { EasingFunction = ease });
        }

        async void Load() => icon.Source = await DockIcons.GetAsync(app.App.Target, app.App.Name, "", _app.Settings.Current.DockIconFolder, 68) ?? (app.App.Path.Length > 0 ? await IconLoader.GetAsync(app.App.Path, 68, true) : null);
    }

    private Border Face(AppWindow window, Thickness margin, double opacity)
    {
        var face = new Border { CornerRadius = new CornerRadius(9), Margin = margin, Opacity = opacity, BorderThickness = new Thickness(1), Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Direction = 270, Opacity = 0.38, RenderingBias = RenderingBias.Performance } };
        face.SetResourceReference(Border.BorderBrushProperty, "Track");
        if (_host.Picture(window.Handle) is { } picture) face.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        else
        {
            // Belum pernah terlihat sejak Lekuk berjalan, misalnya jendela yang sudah diperkecil sejak awal.
            face.SetResourceReference(Border.BackgroundProperty, "Panel");
            var title = Make.Text(window.Title, "Dim", 12);
            (title.TextWrapping, title.TextTrimming, title.Margin, title.TextAlignment, title.HorizontalAlignment) = (TextWrapping.Wrap, TextTrimming.CharacterEllipsis, new Thickness(12, 10, 12, 26), TextAlignment.Center, HorizontalAlignment.Center);
            face.Child = title;
        }
        RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
        return face;
    }

    /// <summary>Jajarannya menyingkir bila ada jendela di tempatnya, dan kembali saat mouse menyentuh tepi layar.</summary>
    public void CheckSpace()
    {
        if (_hwnd == 0 || Fixed is not null) return;
        bool full = _monitor.Left == 0 && _monitor.Top == 0 ? _app.IsFullscreen : DisplayInfo.IsFullscreenAppActive(_monitor);
        if (full != _full) { _full = full; this.Show(!full && _cards.Children.Count > 0); }
        if (!full) Slide(!_inside && Covered());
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
        double away = OnRight ? Wide : -Wide;
        _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(hide ? away : 0, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 220 : 1)) { EasingFunction = new CubicEase() });
    }

    protected override void OnClosed(EventArgs e)
    {
        _hwnd = 0;
        base.OnClosed(e);
    }
}
