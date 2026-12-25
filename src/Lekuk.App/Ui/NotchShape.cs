using System.Windows;
using System.Windows.Media;

namespace Lekuk.App.Ui;

/// <summary>Bentuk notch. Progress (0 tertutup, 1 terbuka) menggerakkan bentuk di antara dua ukuran.</summary>
public sealed class NotchShape : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = Animated(nameof(Progress), 0);
    public static readonly DependencyProperty ClosedWidthProperty = Animated(nameof(ClosedWidth), 204);
    public static readonly DependencyProperty ClosedHeightProperty = Animated(nameof(ClosedHeight), 34);
    public static readonly DependencyProperty OpenWidthProperty = Animated(nameof(OpenWidth), 560);
    public static readonly DependencyProperty OpenHeightProperty = Animated(nameof(OpenHeight), 208);

    private static readonly Brush Sheen = new LinearGradientBrush(Color.FromArgb(17, 255, 255, 255), Colors.Transparent, 90);
    private static readonly Brush GlassSheen = new LinearGradientBrush([new(Color.FromArgb(38, 255, 255, 255), 0), new(Color.FromArgb(10, 255, 255, 255), 0.4), new(Color.FromArgb(20, 255, 255, 255), 1)], new Point(0.2, 0), new Point(0.8, 1));
    private static readonly Pen Rim = new(new LinearGradientBrush(
        [new(Color.FromArgb(64, 255, 255, 255), 0), new(Color.FromArgb(16, 255, 255, 255), 0.55),
         new(Color.FromArgb(41, 255, 255, 255), 1)], 36), 1);
    private bool _floating;
    private Brush _fill = Brushes.Black;
    private Brush? _grain;
    private ImageBrush? _glass;
    private Rect _glassAt;
    // Warna sampul lagu: hampir tidak ada di tepi atas, penuh di bawah.
    private readonly GradientStop _glowTop = new(Color.FromArgb(0, 0, 0, 0), 0), _glowBottom = new(Color.FromArgb(0, 0, 0, 0), 1);
    private readonly LinearGradientBrush _glow;
    private Color? _glowing;

    public NotchShape() => _glow = new([_glowTop, _glowBottom], new Point(0.3, 0), new Point(0.7, 1));

    /// <summary>Mewarnai latarnya, atau null untuk kembali ke warna tema.</summary>
    public void Glow(Color? color)
    {
        if (color == _glowing) return;
        // Memudar dari warna yang sama, supaya tidak lewat abu-abu.
        if (_glowing is null && color is { } first) Paint(first with { A = 0 }, 0);
        Paint(color ?? _glowing!.Value with { A = 0 }, 420);
        _glowing = color;
    }

    private void Paint(Color color, double milliseconds)
    {
        foreach (var (stop, share) in new[] { (_glowTop, 0.3), (_glowBottom, 1.0) })
            stop.Play(GradientStop.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(color with { A = (byte)(color.A * share) }, Motion.Time(milliseconds)));
    }

    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public double ClosedWidth { get => (double)GetValue(ClosedWidthProperty); set => SetValue(ClosedWidthProperty, value); }
    public double ClosedHeight { get => (double)GetValue(ClosedHeightProperty); set => SetValue(ClosedHeightProperty, value); }
    public double OpenWidth { get => (double)GetValue(OpenWidthProperty); set => SetValue(OpenWidthProperty, value); }
    public double OpenHeight { get => (double)GetValue(OpenHeightProperty); set => SetValue(OpenHeightProperty, value); }

    // Tingginya sedikit menyusul lebarnya, jadi notch terasa mengalir turun, bukan sekadar membesar.
    public Size Current => new(Math.Max(0, Lerp(ClosedWidth, OpenWidth)), Math.Max(0, ClosedHeight + (OpenHeight - ClosedHeight) * (Progress is > 0 and < 1 ? Math.Pow(Progress, 1.3) : Progress)));

    public event Action? GeometryChanged;

    public void Configure(bool floating, Brush fill, Brush? grain)
    {
        (_floating, _fill, _grain) = (floating, fill, grain);
        InvalidateVisual();
        GeometryChanged?.Invoke();
    }

    /// <summary>Gambar yang terlihat menembus notch, atau null.</summary>
    /// <param name="area">Letak gambarnya, dihitung dari titik tengah atas bentuk ini.</param>
    public void Behind(ImageSource? image, Rect area)
    {
        if (image == _glass?.ImageSource && area == _glassAt) return;
        _glassAt = area;
        if (image != _glass?.ImageSource) _glass = image is null ? null : new ImageBrush(image) { ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
        if (_glass is not null) RenderOptions.SetBitmapScalingMode(_glass, BitmapScalingMode.HighQuality);
        PlaceGlass();
        InvalidateVisual();
    }

    private void PlaceGlass() { if (_glass is not null) _glass.Viewport = Rect.Offset(_glassAt, ActualWidth / 2, 0); }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        PlaceGlass();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (w, h) = (Current.Width, Current.Height);
        double left = (ActualWidth - w) / 2;
        if (_floating)
        {
            double radius = Lerp(ClosedHeight / 2, 30);
            var area = new Rect(left, 0, w, h);
            if (_glass is not null) dc.DrawRoundedRectangle(_glass, null, area, radius, radius);
            dc.DrawRoundedRectangle(_fill, null, area, radius, radius);
            dc.DrawRoundedRectangle(_glow, null, area, radius, radius);
            if (_grain is not null) dc.DrawRoundedRectangle(_grain, null, area, radius, radius);
            dc.DrawRoundedRectangle(_glass is null ? Sheen : GlassSheen, Rim, area, radius, radius);
        }
        else
        {
            var outline = AttachedOutline(left, w, h);
            if (_glass is not null) dc.DrawGeometry(_glass, null, outline);
            dc.DrawGeometry(_fill, null, outline);
            dc.DrawGeometry(_glow, null, outline);
            if (_grain is not null) dc.DrawGeometry(_grain, null, outline);
            dc.DrawGeometry(_glass is null ? Sheen : GlassSheen, Rim, outline);
        }
    }

    // Tepi atas menempel ke layar lewat lengkung cekung, sudut bawah membulat.
    private Geometry AttachedOutline(double left, double w, double h)
    {
        double shoulder = Math.Min(Lerp(7, 14), h / 2), r = Math.Min(Lerp(13, 28), h / 2), right = left + w;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(left - shoulder, 0), true, true);
            c.QuadraticBezierTo(new Point(left, 0), new Point(left, shoulder), true, true);
            c.LineTo(new Point(left, h - r), true, true);
            c.ArcTo(new Point(left + r, h), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, true);
            c.LineTo(new Point(right - r, h), true, true);
            c.ArcTo(new Point(right, h - r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, true);
            c.LineTo(new Point(right, shoulder), true, true);
            c.QuadraticBezierTo(new Point(right, 0), new Point(right + shoulder, 0), true, true);
        }
        g.Freeze();
        return g;
    }

    private double Lerp(double a, double b) => a + (b - a) * Progress;

    private static DependencyProperty Animated(string name, double initial) => DependencyProperty.Register(
        name, typeof(double), typeof(NotchShape),
        new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((NotchShape)d).GeometryChanged?.Invoke()));
}
