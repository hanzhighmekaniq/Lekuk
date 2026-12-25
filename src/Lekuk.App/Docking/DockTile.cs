using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Satu ikon di Dock beserta titik penanda berjalan dan namanya.</summary>
public sealed class DockTile : Button
{
    private readonly AppServices _app;
    private readonly Grid _face = new();
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly ScaleTransform _zoom = new(1, 1);
    private readonly TranslateTransform _shift = new();
    private double _size;
    private string _look = "";

    public DockTile(AppServices app, DockItem? pin, RunningApp? running)
    {
        (_app, Pin, Running) = (app, pin, running);
        (Focusable, OverridesDefaultStyle, HorizontalAlignment, VerticalAlignment) = (false, true, HorizontalAlignment.Left, VerticalAlignment.Top);
        Template = new ControlTemplate(typeof(DockTile)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        Content = _face;
        RenderTransform = new TransformGroup { Children = { _zoom, _shift } };
        Dot.IsHitTestVisible = Label.IsHitTestVisible = false;
        Dot.SetResourceReference(Border.BackgroundProperty, "FgDim");
        Label.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
    }

    // Klik diurus DockWindow. Bila tombol ini sempat menangkap mouse, semua klik berikutnya di Dock jatuh ke ikon ini.
    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e) { }

    /// <summary>Isi yang tersemat; null berarti hanya tampil selama berjalan.</summary>
    public DockItem? Pin { get; set; }
    public RunningApp? Running { get; set; }
    public DockKind Kind => Pin?.Kind ?? DockKind.App;
    public string Key => KeyOf(Pin, Running);
    public static string KeyOf(DockItem? pin, RunningApp? running) => pin is null ? "jalan|" + running!.App.Target : $"{pin.Kind}|{pin.Target}|{pin.Arguments}|{pin.Icon}|{string.Join(',', pin.Items.Select(i => i.Target))}";

    public Border Dot { get; } = new() { Height = 4, Width = 4, CornerRadius = new CornerRadius(2), Visibility = Visibility.Hidden };
    public TextBlock Label { get; } = new() { FontSize = 11, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <summary>0 sampai 1; ikon baru tumbuh dan ikon yang pergi menyusut.</summary>
    public double Presence { get; set; }
    public bool IsLeaving { get; set; }
    public double BaseWidth => Kind == DockKind.Separator ? Math.Round(_size * 0.3) : _size;
    /// <summary>Waktu mulai melompat; null bila diam.</summary>
    public TimeSpan? BounceFrom { get; set; }
    public int Bounces { get; set; }
    /// <summary>Aplikasi yang digeser akan masuk ke grup ini.</summary>
    public bool IsTarget { get; set; }

    public string Title => Pin switch
    {
        null => Running!.App.Name,
        { Name.Length: > 0 } pin => T(pin.Name),
        { Kind: DockKind.Player } => _app.Media.Current is { Title.Length: > 0 } media ? media.Title : T("Tidak ada lagu"),
        { Kind: DockKind.Separator } => "",
        _ => T(DockText.Name(Pin.Kind)),
    };

    /// <param name="largest">Skala terbesar saat ditunjuk; ikonnya dimuat sebesar itu supaya tetap tajam.</param>
    public void Build(double size, double largest, double dpi, string packFolder, bool light, bool trashEmpty)
    {
        AutomationProperties.SetName(this, Title.Length > 0 ? Title : T(DockText.Name(DockKind.Separator)));
        string look = $"{size}|{largest}|{dpi}|{packFolder}|{(Kind == DockKind.Trash ? trashEmpty : "")}|{(Kind == DockKind.Start ? $"{_app.Settings.Current.StartLogo}{_app.Settings.Current.StartImage}{_app.Settings.Current.Accent}" : "")}|{(Kind == DockKind.Player ? _app.Media.Current?.Title + _app.Media.Current?.IsPlaying + (_app.Media.Cover?.GetHashCode() ?? 0) : "")}|{light}";
        if (_look == look) return;
        _look = look;
        _size = size;
        int pixels = (int)Math.Ceiling(size * largest * dpi);
        (Width, Height) = (BaseWidth, size);
        _zoom.CenterY = size;
        _face.Children.Clear();
        switch (Kind)
        {
            case DockKind.Separator:
                var line = new Border { Width = 1, Height = Math.Round(size * 0.62), HorizontalAlignment = HorizontalAlignment.Center };
                line.SetResourceReference(Border.BackgroundProperty, "Track");
                _face.Background = Brushes.Transparent;
                _face.Children.Add(line);
                break;
            case DockKind.Start: _face.Children.Add(StartMark.Tile(_app.Settings.Current, size)); break;
            case DockKind.Search: Glyph("\uE721", 0x3A, 0x3A, 0x42); break;
            case DockKind.Control: Glyph("\uE713", 0x5B, 0x63, 0x70); break;
            case DockKind.Notes: Glyph("\uE70B", 0xE0, 0x9B, 0x12); break;
            case DockKind.Desktop: Glyph("\uE8FC", 0x2F, 0x6F, 0xC4); break;
            case DockKind.Player: Player(size); break;
            case DockKind.Group: Group(size, dpi, packFolder); break;
            case DockKind.Downloads: Load(ShellPlaces.Downloads, ""); break;
            case DockKind.Trash: Load(ShellPlaces.RecycleBin, ""); break;
            default: Load(Pin?.Target ?? Running!.App.Target, Pin?.Icon ?? ""); break;
        }

        async void Load(string target, string custom)
        {
            _face.Children.Add(_image);
            var icon = await DockIcons.GetAsync(target, Title, custom, packFolder, pixels, Kind == DockKind.Trash);
            if (_look != look) return;
            // Aplikasi yang belum tercatat di Menu Mulai memakai ikon programnya sendiri.
            _image.Source = icon ?? (Running?.App.Path is { Length: > 0 } path ? await IconLoader.GetAsync(path, pixels, true) : null);
            if (_image.Source is null) Glyph("\uECAA", 0x4A, 0x4A, 0x52);
        }

        void Glyph(string icon, byte r, byte g, byte b)
        {
            _face.Children.Clear();
            _face.Children.Add(Squircle(size, r, g, b));
            var glyph = Make.Glyph(icon, size * 0.46);
            (glyph.Foreground, glyph.HorizontalAlignment) = (Brushes.White, HorizontalAlignment.Center);
            _face.Children.Add(glyph);
        }
    }

    private void Player(double size)
    {
        var cover = Squircle(size, 0x3A, 0x3A, 0x42);
        if (_app.Media.Cover is { } image) cover.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        _face.Children.Add(cover);
        double side = Math.Round(size * 0.5);
        var disc = new Border { Width = side, Height = side, CornerRadius = new CornerRadius(side / 2), Background = new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var glyph = Make.Glyph(_app.Media.Current is { IsPlaying: true } ? "\uE769" : _app.Media.Current is null ? "\uE8D6" : "\uE768", side * 0.5);
        (glyph.Foreground, glyph.HorizontalAlignment) = (Brushes.White, HorizontalAlignment.Center);
        disc.Child = glyph;
        _face.Children.Add(disc);
    }

    private void Group(double size, double dpi, string packFolder)
    {
        var back = new Border { Margin = new Thickness(size * 0.04), CornerRadius = new CornerRadius(size * 0.23), Padding = new Thickness(size * 0.1) };
        back.SetResourceReference(Border.BackgroundProperty, "Track");
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 2 };
        foreach (var item in Pin!.Items.Take(4))
        {
            var mini = new Image { Margin = new Thickness(size * 0.02) };
            RenderOptions.SetBitmapScalingMode(mini, BitmapScalingMode.HighQuality);
            grid.Children.Add(mini);
            Fill(mini, item);
        }
        back.Child = grid;
        _face.Children.Add(back);

        async void Fill(Image mini, DockItem item) => mini.Source = await DockIcons.GetAsync(item.Target, item.Name, item.Icon, packFolder, (int)Math.Ceiling(size * 0.7 * dpi));
    }

    public static Border Squircle(double size, byte r, byte g, byte b) => new()
    {
        Margin = new Thickness(size * 0.04), CornerRadius = new CornerRadius(size * 0.23),
        Background = new LinearGradientBrush(Color.FromRgb(Lift(r), Lift(g), Lift(b)), Color.FromRgb(r, g, b), 90),
    };

    private static byte Lift(byte value) => (byte)Math.Min(255, value + 26);

    /// <param name="bottom">Garis alas ikon.</param>
    public void Move(double left, double bottom, double scale, bool settled)
    {
        double zoom = scale * Presence * (IsTarget ? 1.12 : 1);
        if (_zoom.ScaleX != zoom) _zoom.ScaleX = _zoom.ScaleY = zoom;
        if (_shift.X != left) _shift.X = left;
        if (_shift.Y != bottom - _size) _shift.Y = bottom - _size;
        double opacity = Math.Clamp(Presence * 1.4 - 0.2, 0, 1);
        if (Opacity != opacity) Opacity = opacity;
        // Selagi bergerak cukup penskalaan cepat; setelah diam barulah yang paling halus.
        var mode = settled ? BitmapScalingMode.HighQuality : BitmapScalingMode.Linear;
        if (RenderOptions.GetBitmapScalingMode(_image) != mode) RenderOptions.SetBitmapScalingMode(_image, mode);
    }

    public void Mark(bool active, bool flashing)
    {
        bool running = Running is not null;
        Dot.Visibility = running ? Visibility.Visible : Visibility.Hidden;
        Dot.Width = active ? 16 : Running?.Windows.Length > 1 ? 9 : 4;
        if (active) Dot.SetResourceReference(Border.BackgroundProperty, "Accent");
        else if (flashing) Dot.Background = Theme.Orange;
        else Dot.SetResourceReference(Border.BackgroundProperty, "FgDim");
        AutomationProperties.SetHelpText(this, flashing ? T("Butuh perhatian") : running ? T("{0} jendela terbuka", Running!.Windows.Length) : "");
    }
}

/// <summary>Logo tombol Menu Mulai, dipakai di Dock dan bar atas.</summary>
public static class StartMark
{
    // Logo HanzDeck, empat jendela, dan sembilan titik.
    private static readonly Dictionary<StartLogo, Geometry> Shapes = new()
    {
        [StartLogo.Lekuk] = Logo.Shape,
        [StartLogo.Windows] = Geometry.Parse("M0,0 H9.4 V9.4 H0 Z M10.6,0 H20 V9.4 H10.6 Z M0,10.6 H9.4 V20 H0 Z M10.6,10.6 H20 V20 H10.6 Z"),
        [StartLogo.Grid] = Dots(),
    };

    private static Geometry Dots()
    {
        var group = new GeometryGroup();
        for (int i = 0; i < 9; i++) group.Children.Add(new EllipseGeometry(new Point(i % 3 * 7 + 2, i / 3 * 7 + 2), 2, 2));
        group.Freeze();
        return group;
    }

    /// <summary>Hanya bentuknya, tanpa latar.</summary>
    public static FrameworkElement Create(AppSettings settings, double size, Brush? fill = null)
    {
        if (settings.StartLogo == StartLogo.Image)
        {
            var image = new Image { Width = size, Height = size, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Load(image, settings.StartImage, size);
            return image;
        }
        var shape = new System.Windows.Shapes.Path { Data = Shapes[settings.StartLogo], Stretch = Stretch.Uniform, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (fill is not null) shape.Fill = fill; else shape.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Fg");
        return shape;

        static async void Load(Image image, string file, double size) => image.Source = await DockIcons.ReadAsync(file, (int)Math.Ceiling(size * 2));
    }

    public static FrameworkElement Tile(AppSettings settings, double size)
    {
        if (settings.StartLogo == StartLogo.Image) return Create(settings, size);
        var grid = new Grid();
        grid.Children.Add(DockTile.Squircle(size, 0x18, 0x18, 0x1C));
        grid.Children.Add(Create(settings, Math.Round(size * (settings.StartLogo == StartLogo.Lekuk ? 0.48 : 0.42)), Theme.Accent));
        return grid;
    }
}
