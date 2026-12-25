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
    private static readonly Pen Rim = new(new LinearGradientBrush(
        [new(Color.FromArgb(64, 255, 255, 255), 0), new(Color.FromArgb(16, 255, 255, 255), 0.55),
         new(Color.FromArgb(41, 255, 255, 255), 1)], 36), 1);
    private bool _floating;
    private Brush _fill = Brushes.Black;
    private Brush? _grain;

    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public double ClosedWidth { get => (double)GetValue(ClosedWidthProperty); set => SetValue(ClosedWidthProperty, value); }
    public double ClosedHeight { get => (double)GetValue(ClosedHeightProperty); set => SetValue(ClosedHeightProperty, value); }
    public double OpenWidth { get => (double)GetValue(OpenWidthProperty); set => SetValue(OpenWidthProperty, value); }
    public double OpenHeight { get => (double)GetValue(OpenHeightProperty); set => SetValue(OpenHeightProperty, value); }

    public Size Current => new(Math.Max(0, Lerp(ClosedWidth, OpenWidth)), Math.Max(0, Lerp(ClosedHeight, OpenHeight)));

    public event Action? GeometryChanged;

    public void Configure(bool floating, Brush fill, Brush? grain)
    {
        (_floating, _fill, _grain) = (floating, fill, grain);
        InvalidateVisual();
        GeometryChanged?.Invoke();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (w, h) = (Current.Width, Current.Height);
        double left = (ActualWidth - w) / 2;
        if (_floating)
        {
            double radius = Lerp(ClosedHeight / 2, 30);
            var area = new Rect(left, 0, w, h);
            dc.DrawRoundedRectangle(_fill, null, area, radius, radius);
            if (_grain is not null) dc.DrawRoundedRectangle(_grain, null, area, radius, radius);
            dc.DrawRoundedRectangle(Sheen, Rim, area, radius, radius);
        }
        else
        {
            var outline = AttachedOutline(left, w, h);
            dc.DrawGeometry(_fill, null, outline);
            if (_grain is not null) dc.DrawGeometry(_grain, null, outline);
            dc.DrawGeometry(Sheen, Rim, outline);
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
