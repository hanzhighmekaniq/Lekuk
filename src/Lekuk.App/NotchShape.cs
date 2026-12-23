using System.Windows;
using System.Windows.Media;

namespace Lekuk.App;

/// <summary>Bentuk notch. Satu nilai Progress (0 tertutup, 1 terbuka) menggerakkan semuanya.</summary>
public sealed class NotchShape : FrameworkElement
{
    public static readonly Size ClosedSize = new(196, 34);
    public static readonly Size OpenSize = new(520, 176);

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(NotchShape),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((NotchShape)d).ProgressChanged?.Invoke()));

    private static readonly Brush Fill = Freeze(new SolidColorBrush(Color.FromRgb(0x08, 0x08, 0x0A)));

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public event Action? ProgressChanged;

    protected override void OnRender(DrawingContext dc) => dc.DrawGeometry(Fill, null, Outline());

    /// <summary>Tepi atas menempel ke layar lewat lengkung cekung, sudut bawah membulat.</summary>
    public Geometry Outline()
    {
        double w = Lerp(ClosedSize.Width, OpenSize.Width), h = Lerp(ClosedSize.Height, OpenSize.Height);
        double shoulder = Lerp(7, 14), r = Lerp(13, 28);
        double left = (ActualWidth - w) / 2, right = left + w;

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
        return Freeze(g);
    }

    private double Lerp(double a, double b) => a + (b - a) * Progress;

    private static T Freeze<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }
}
