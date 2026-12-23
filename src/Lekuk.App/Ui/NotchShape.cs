using System.Windows;
using System.Windows.Media;

namespace Lekuk.App.Ui;

/// <summary>Bentuk notch. Progress (0 tertutup, 1 terbuka) menggerakkan bentuk di antara dua ukuran.</summary>
public sealed class NotchShape : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = Animated(nameof(Progress), 0);
    public static readonly DependencyProperty ClosedWidthProperty = Animated(nameof(ClosedWidth), 204);
    public static readonly DependencyProperty OpenWidthProperty = Animated(nameof(OpenWidth), 560);
    public static readonly DependencyProperty OpenHeightProperty = Animated(nameof(OpenHeight), 208);

    private double _closedHeight = 34;
    private bool _floating;
    private Brush _fill = Brushes.Black;

    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public double ClosedWidth { get => (double)GetValue(ClosedWidthProperty); set => SetValue(ClosedWidthProperty, value); }
    public double OpenWidth { get => (double)GetValue(OpenWidthProperty); set => SetValue(OpenWidthProperty, value); }
    public double OpenHeight { get => (double)GetValue(OpenHeightProperty); set => SetValue(OpenHeightProperty, value); }

    public Size Current => new(Math.Max(0, Lerp(ClosedWidth, OpenWidth)), Math.Max(0, Lerp(_closedHeight, OpenHeight)));

    public event Action? GeometryChanged;

    public void Configure(double closedHeight, bool floating, Brush fill)
    {
        (_closedHeight, _floating, _fill) = (closedHeight, floating, fill);
        InvalidateVisual();
        GeometryChanged?.Invoke();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (w, h) = (Current.Width, Current.Height);
        double left = (ActualWidth - w) / 2;
        if (_floating)
        {
            double radius = Lerp(_closedHeight / 2, 30);
            dc.DrawRoundedRectangle(_fill, null, new Rect(left, 0, w, h), radius, radius);
        }
        else
        {
            dc.DrawGeometry(_fill, null, AttachedOutline(left, w, h));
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
            c.QuadraticBezierTo(new Point(left, 0), new Point(left, shoulder), false, true);
            c.LineTo(new Point(left, h - r), false, true);
            c.ArcTo(new Point(left + r, h), new Size(r, r), 0, false, SweepDirection.Counterclockwise, false, true);
            c.LineTo(new Point(right - r, h), false, true);
            c.ArcTo(new Point(right, h - r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, false, true);
            c.LineTo(new Point(right, shoulder), false, true);
            c.QuadraticBezierTo(new Point(right, 0), new Point(right + shoulder, 0), false, true);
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
