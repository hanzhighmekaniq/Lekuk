using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lekuk.App.Ui;

/// <summary>Kaset yang gulungannya berputar selama lagu berjalan.</summary>
public sealed class CassetteView : FrameworkElement
{
    private static readonly DependencyProperty AngleProperty = DependencyProperty.Register(
        "Angle", typeof(double), typeof(CassetteView), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly Brush Shell = Brush(0x2B, 0x2B, 0x30), Paper = Brush(0xF1, 0xE9, 0xD8), Ink = Brush(0x2A, 0x25, 0x20),
        Window = Brush(0x15, 0x15, 0x18), Tape = Brush(0x4A, 0x36, 0x2B), Reel = Brush(0xF5, 0xF5, 0xF7);

    private string _label = "";
    private bool _spinning;

    public CassetteView() => this.Drawn();

    public string Label
    {
        get => _label;
        set { if (_label != value) { _label = value; InvalidateVisual(); } }
    }

    public void Spin(bool on)
    {
        if (_spinning == on) return;
        _spinning = on;
        double from = (double)GetValue(AngleProperty) % 360;
        if (!on || !SystemParameters.ClientAreaAnimation)
        {
            BeginAnimation(AngleProperty, null);
            SetValue(AngleProperty, from);
            return;
        }
        var turn = new DoubleAnimation(from, from + 360, TimeSpan.FromSeconds(4)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(turn, 30);
        BeginAnimation(AngleProperty, turn);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, k = w / 136;
        dc.DrawRoundedRectangle(Shell, null, new Rect(0, 0, w, h), 9 * k, 9 * k);
        var paper = new Rect(9 * k, 8 * k, w - 18 * k, h - 26 * k);
        dc.DrawRoundedRectangle(Paper, null, paper, 4 * k, 4 * k);
        dc.DrawRectangle(Theme.Accent, null, new Rect(paper.X, paper.Bottom - 12 * k, paper.Width, 6 * k));

        var text = new FormattedText(_label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 9.5 * k, Ink,
            VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = paper.Width - 12 * k, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        dc.DrawText(text, new Point(paper.X + 6 * k, paper.Y + 3 * k));

        var window = new Rect(30 * k, 27 * k, w - 60 * k, 26 * k);
        dc.DrawRoundedRectangle(Window, null, window, 13 * k, 13 * k);
        DrawReel(dc, new Point(window.X + 13 * k, window.Y + 13 * k), k, 15 * k);
        DrawReel(dc, new Point(window.Right - 13 * k, window.Y + 13 * k), k, 9 * k);
        dc.DrawGeometry(Window, null, Trapezoid(w, h, k));
    }

    private void DrawReel(DrawingContext dc, Point center, double k, double tape)
    {
        dc.PushClip(new EllipseGeometry(center, 12.5 * k, 12.5 * k));
        dc.DrawEllipse(Tape, null, center, tape, tape);
        dc.Pop();
        dc.DrawEllipse(Reel, null, center, 7.5 * k, 7.5 * k);
        dc.PushTransform(new RotateTransform((double)GetValue(AngleProperty), center.X, center.Y));
        for (int i = 0; i < 6; i++)
        {
            dc.PushTransform(new RotateTransform(i * 60, center.X, center.Y));
            dc.DrawRectangle(Window, null, new Rect(center.X - 0.9 * k, center.Y - 7.5 * k, 1.8 * k, 3.4 * k));
            dc.Pop();
        }
        dc.Pop();
        dc.DrawEllipse(Window, null, center, 3 * k, 3 * k);
    }

    private static Geometry Trapezoid(double w, double h, double k)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(34 * k, h - 13 * k), true, true);
        c.LineTo(new Point(w - 34 * k, h - 13 * k), true, false);
        c.LineTo(new Point(w - 27 * k, h), true, false);
        c.LineTo(new Point(27 * k, h), true, false);
        return g;
    }

    private static Brush Brush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
