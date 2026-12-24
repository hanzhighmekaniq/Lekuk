using System.Windows;
using System.Windows.Media;

namespace Lekuk.App.Ui;

/// <summary>Langit menurut jam, dengan lintasan matahari dan titik tiap waktu ibadah.</summary>
public sealed class SkyView : FrameworkElement
{
    private double _now, _rise = 6, _set = 18;
    private double[] _marks = [];
    private double _next = -1;

    public SkyView() => this.Drawn();

    /// <summary>Semua dalam jam, 0 sampai 24.</summary>
    public void Set(double now, double sunrise, double sunset, double[] marks, double next)
    {
        (_now, _rise, _set, _marks, _next) = (now, sunrise, sunset, marks, next);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 14, 14));
        var (top, bottom) = Colors();
        dc.DrawRectangle(new LinearGradientBrush(top, bottom, 90), null, new Rect(0, 0, w, h));

        double horizon = h * 0.76;
        dc.DrawLine(new Pen(White(0x40), 1), new(0, horizon), new(w, horizon));
        var path = new StreamGeometry();
        using (var c = path.Open())
        {
            c.BeginFigure(At(0), false, false);
            for (double t = 0.25; t <= 24; t += 0.25) c.LineTo(At(t), true, true);
        }
        dc.DrawGeometry(null, new Pen(White(0x5C), 1.5), path);
        foreach (double mark in _marks)
            dc.DrawEllipse(White(mark == _next ? (byte)0xFF : (byte)0xA6), null, At(mark), mark == _next ? 4 : 3, mark == _next ? 4 : 3);

        var body = At(_now);
        bool day = _now >= _rise && _now <= _set;
        var color = day ? Color.FromRgb(0xFF, 0xD1, 0x66) : Color.FromRgb(0xE4, 0xE8, 0xF7);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x38, color.R, color.G, color.B)), null, body, 15, 15);
        dc.DrawEllipse(new SolidColorBrush(color), null, body, 8, 8);
        dc.Pop();

        Point At(double t)
        {
            double length = Math.Max(1, _set - _rise), height = t >= _rise && t <= _set
                ? Math.Sin(Math.PI * (t - _rise) / length)
                : -Math.Sin(Math.PI * (t > _set ? t - _set : t + 24 - _set) / (24 - length)) * 0.28;
            return new(t / 24 * w, horizon - height * h * 0.56);
        }
    }

    private (Color Top, Color Bottom) Colors()
    {
        static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        var night = (C(0x0C1230), C(0x232C5C));
        var dawn = (C(0x2A2C63), C(0xB8665A));
        var day = (C(0x1B5AA6), C(0x4D92D4));
        double t = _now;
        double Near(double edge) => Math.Clamp(1 - Math.Abs(t - edge) / 1.1, 0, 1);
        var plain = t > _rise && t < _set ? day : night;
        double mix = Math.Max(Near(_rise), Near(_set));
        return (Mix(plain.Item1, dawn.Item1, mix), Mix(plain.Item2, dawn.Item2, mix));
    }

    private static Color Mix(Color a, Color b, double t) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    private static Brush White(byte alpha) => new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
}
