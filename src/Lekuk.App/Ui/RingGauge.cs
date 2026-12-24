using System.Windows;
using System.Windows.Media;

namespace Lekuk.App.Ui;

/// <summary>Cincin kecil berisi nilai 0 sampai 1.</summary>
public sealed class RingGauge : FrameworkElement
{
    private double _value;
    private Brush _track = Brushes.Gray, _fill = Brushes.White;

    public RingGauge() => this.Drawn();

    public void Set(double value, Brush fill, Brush track)
    {
        value = Math.Clamp(value, 0, 1);
        if (value == _value && ReferenceEquals(fill, _fill) && ReferenceEquals(track, _track)) return;
        (_value, _fill, _track) = (value, fill, track);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double thickness = Math.Max(2.5, ActualWidth * 0.11), r = (ActualWidth - thickness) / 2;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(_track, thickness), center, r, r);
        if (_value <= 0) return;

        var pen = new Pen(_fill, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (_value >= 0.999)
        {
            dc.DrawEllipse(null, pen, center, r, r);
            return;
        }
        double angle = _value * 2 * Math.PI;
        var arc = new StreamGeometry();
        using (var c = arc.Open())
        {
            c.BeginFigure(new Point(center.X, center.Y - r), false, false);
            c.ArcTo(new Point(center.X + r * Math.Sin(angle), center.Y - r * Math.Cos(angle)),
                new Size(r, r), 0, _value > 0.5, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, pen, arc);
    }
}
