using System.Windows;
using System.Windows.Media;

namespace Lekuk.App;

/// <summary>Bentuk notch. Satu nilai Progress (0 tertutup, 1 terbuka) menggerakkan semuanya.</summary>
public sealed class NotchShape : FrameworkElement
{
    public static readonly Size OpenSize = new(540, 208);

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(NotchShape),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((NotchShape)d).ProgressChanged?.Invoke()));

    public static readonly DependencyProperty ClosedWidthProperty = DependencyProperty.Register(
        nameof(ClosedWidth), typeof(double), typeof(NotchShape),
        new FrameworkPropertyMetadata(204.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private double _closedHeight = 34;
    private bool _floating;
    private Brush _fill = Brushes.Black;

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public double ClosedWidth
    {
        get => (double)GetValue(ClosedWidthProperty);
        set => SetValue(ClosedWidthProperty, value);
    }

    public event Action? ProgressChanged;

    public void Configure(double closedHeight, bool floating, Brush fill)
    {
        (_closedHeight, _floating, _fill) = (closedHeight, floating, fill);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = Lerp(ClosedWidth, OpenSize.Width), h = Lerp(_closedHeight, OpenSize.Height);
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
        double shoulder = Lerp(7, 14), r = Lerp(13, 28), right = left + w;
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
}
