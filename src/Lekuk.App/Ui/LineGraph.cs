using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Lekuk.Core;

namespace Lekuk.App.Ui;

/// <summary>Grafik satu menit terakhir dengan satu skala. Deret pertama memakai warna aksen, sisanya warna teks redup.</summary>
public sealed class LineGraph : FrameworkElement
{
    private const double Dot = 3.5, Edge = 5;
    private readonly LoadHistory[] _series;
    private readonly double _low;
    private double _high;
    private int? _at;

    /// <param name="low">Dasar grafiknya, misalnya 30 untuk suhu.</param>
    /// <param name="high">Puncaknya; dinaikkan bila datanya lebih tinggi.</param>
    public LineGraph(double low, double high, params LoadHistory[] series)
    {
        (_low, _high, _series, Height) = (low, high, series, 62);
        this.Drawn();
        MouseMove += (_, e) => Point((int)Math.Round((e.GetPosition(this).X - Edge) / Step));
        MouseLeave += (_, _) => Point(null);
    }

    /// <summary>Detik yang ditunjuk mouse, sebagai indeks riwayat; null bila mouse tidak di atasnya.</summary>
    public int? Pointed => _at;
    public double High => _high;
    public event Action? PointedChanged;

    private double Step => Math.Max(1, ActualWidth - 2 * Edge) / LoadHistory.Seconds;

    private void Point(int? at)
    {
        if (at is { } i) at = Math.Clamp(i, 0, LoadHistory.Seconds);
        if (at == _at) return;
        _at = at;
        InvalidateVisual();
        PointedChanged?.Invoke();
    }

    public void Refresh()
    {
        double most = _series.SelectMany(s => s.Values).Max() ?? 0;
        if (most > _high) _high = Math.Ceiling(most / 1000) * 1000;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        var track = (Brush)FindResource("Track");
        dc.DrawRoundedRectangle((Brush)FindResource("Faint"), null, new Rect(0, 0, w, h), 8, 8);
        dc.DrawLine(new Pen(track, 1), new Point(Edge, h / 2), new Point(w - Edge, h / 2));
        if (_at is { } at) dc.DrawLine(new Pen((Brush)FindResource("FgFaint"), 1), new Point(X(at), Edge), new Point(X(at), h - Edge));

        // Deret pertama digambar terakhir supaya selalu di depan.
        for (int s = _series.Length - 1; s >= 0; s--)
        {
            var brush = (Brush)FindResource(s == 0 ? "Accent" : "FgDim");
            var values = _series[s].Values;
            int start = -1;
            for (int i = 0; i <= values.Count; i++)
            {
                if (i < values.Count && values[i] is not null) { if (start < 0) start = i; continue; }
                if (start >= 0) Draw(dc, values, start, i - 1, brush, _series.Length == 1);
                start = -1;
            }
            int mark = _at ?? values.Count - 1;
            if (values[mark] is { } value) dc.DrawEllipse(brush, new Pen((Brush)FindResource("Panel"), 2), new Point(X(mark), Y(value)), Dot, Dot);
        }
    }

    private void Draw(DrawingContext dc, IReadOnlyList<double?> values, int from, int to, Brush brush, bool filled)
    {
        var points = Enumerable.Range(from, to - from + 1).Select(i => new Point(X(i), Y(values[i]!.Value))).ToArray();
        if (points.Length < 2) return;
        if (filled)
        {
            dc.PushOpacity(0.14);
            dc.DrawGeometry(brush, null, Shape([new(points[0].X, ActualHeight - Edge), .. points, new(points[^1].X, ActualHeight - Edge)], true));
            dc.Pop();
        }
        dc.DrawGeometry(null, new Pen(brush, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Shape(points, false));
    }

    private static StreamGeometry Shape(Point[] points, bool closed)
    {
        var shape = new StreamGeometry();
        using (var c = shape.Open())
        {
            c.BeginFigure(points[0], closed, closed);
            c.PolyLineTo(points[1..], true, true);
        }
        shape.Freeze();
        return shape;
    }

    private double X(int i) => Edge + i * Step;
    private double Y(double value) => ActualHeight - Edge - Math.Clamp((value - _low) / (_high - _low), 0, 1) * (ActualHeight - 2 * Edge);
}

/// <summary>Satu batang tegak untuk tiap inti prosesor.</summary>
public sealed class CoreBars : FrameworkElement
{
    private const double Gap = 3;
    private double[] _loads = [];

    public CoreBars() => (Height, _) = (30, this.Drawn());

    public void Set(double[] loads)
    {
        if (loads.Length == 0) return;
        _loads = loads;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_loads.Length == 0) return;
        double gap = _loads.Length > 32 ? 1 : Gap, width = Math.Max(1, (ActualWidth - gap * (_loads.Length - 1)) / _loads.Length), r = Math.Min(3, width / 2);
        for (int i = 0; i < _loads.Length; i++)
        {
            double x = i * (width + gap), height = _loads[i] / 100 * ActualHeight;
            dc.DrawRoundedRectangle((Brush)FindResource("Track"), null, new Rect(x, 0, width, ActualHeight), r, r);
            if (height >= 1) dc.DrawRoundedRectangle((Brush)FindResource("Accent"), null, new Rect(x, ActualHeight - height, width, height), Math.Min(r, height / 2), Math.Min(r, height / 2));
        }
    }
}
