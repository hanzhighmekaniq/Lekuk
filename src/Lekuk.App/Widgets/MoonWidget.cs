using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App.Widgets;

/// <summary>Fase bulan malam ini.</summary>
public sealed class MoonWidget : WidgetView
{
    private readonly MoonFace _face = new();
    private readonly TextBlock _name = Bold(15), _lit = Dim("", 12.5);

    protected override void Build()
    {
        _name.TextWrapping = TextWrapping.Wrap;
        if (IsSmall)
        {
            (_face.Width, _face.Height, _face.HorizontalAlignment) = (76, 76, HorizontalAlignment.Left);
            Children.Add(Stack(_face, Inset(_name, 0, 9), _lit));
            return;
        }
        (_face.Width, _face.Height) = (112, 112);
        (_name.FontSize, _lit.FontSize) = (20, 13.5);
        Columns(116, _face, Stack(_name, Inset(_lit, 0, 4)));
    }

    public override void Refresh()
    {
        var moon = Moon.At(DateTimeOffset.Now);
        _face.Set(moon);
        _name.Text = T(moon.Name);
        string lit = T("{0}% terang", (int)Math.Round(moon.Lit * 100));
        _lit.Text = IsSmall ? lit : moon.DaysToFull == 0 ? T("Purnama malam ini") : $"{lit}\n{T("Purnama {0} hari lagi", moon.DaysToFull)}";
    }

    private sealed class MoonFace : FrameworkElement
    {
        private static readonly Brush Light = Frozen(new RadialGradientBrush([new(Color.FromRgb(0xFF, 0xFC, 0xF0), 0), new(Color.FromRgb(0xE8, 0xE2, 0xCF), 0.7), new(Color.FromRgb(0xC9, 0xC2, 0xAE), 1)]) { GradientOrigin = new Point(0.38, 0.34) }),
            Dark = Frozen(new SolidColorBrush(Color.FromRgb(0x3A, 0x3D, 0x4A))), Crater = Frozen(new SolidColorBrush(Color.FromArgb(0x24, 0x5A, 0x54, 0x40)));
        private double _age = -1;

        public MoonFace() => this.Drawn();

        public void Set(Moon moon)
        {
            if (Math.Abs(moon.Age - _age) < 0.002) return;
            _age = moon.Age;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(ActualWidth, ActualHeight) / 2 - 1;
            if (r <= 0 || _age < 0) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            dc.DrawEllipse(Dark, null, c, r, r);
            // Batas terang adalah setengah elips; di belahan bumi utara bulan muda terang di sisi kanan.
            double across = Math.Cos(2 * Math.PI * _age) * r;
            bool growing = _age < 0.5;
            var lit = new StreamGeometry();
            using (var g = lit.Open())
            {
                g.BeginFigure(new Point(c.X, c.Y - r), true, true);
                g.ArcTo(new Point(c.X, c.Y + r), new Size(r, r), 0, false, growing ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
                g.ArcTo(new Point(c.X, c.Y - r), new Size(Math.Abs(across), r), 0, false, across > 0 == growing ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, false);
            }
            lit.Freeze();
            dc.DrawGeometry(Light, null, lit);
            dc.PushClip(lit);
            foreach (var (x, y, size) in new[] { (-0.32, -0.28, 0.2), (0.24, -0.42, 0.13), (0.34, 0.12, 0.22), (-0.12, 0.34, 0.16), (-0.52, 0.2, 0.1), (0.05, -0.05, 0.09) })
                dc.DrawEllipse(Crater, null, new Point(c.X + x * r, c.Y + y * r), size * r, size * r);
            dc.Pop();
        }

        private static Brush Frozen(Brush brush) { brush.Freeze(); return brush; }
    }
}
