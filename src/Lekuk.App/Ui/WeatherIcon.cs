using System.Windows;
using System.Windows.Media;
using Lekuk.Core.Daily;

namespace Lekuk.App.Ui;

/// <summary>Ikon cuaca yang digambar sendiri pada bidang 24 x 24.</summary>
public sealed class WeatherIcon : FrameworkElement
{
    private static readonly Geometry Cloud = Frozen("M6.8,19 A4.6,4.6 0 0 1 6.4,9.85 A6.2,6.2 0 0 1 18.2,9.2 A4.95,4.95 0 0 1 17.6,19 Z");
    private static readonly Geometry Moon = Frozen("M15,3.6 A9,9 0 1 0 20.6,14.8 A7.3,7.3 0 0 1 15,3.6 Z");
    private static readonly Geometry Bolt = Frozen("M13.2,13.2 L9.2,18.6 L11.9,18.6 L10.8,23.2 L15.2,17 L12.5,17 L14,13.2 Z");
    private static readonly Brush Sun = Color(0xFF, 0xB3, 0x40), Rain = Color(0x4D, 0xA3, 0xFF);

    private Sky _sky;
    private bool _isDay = true;

    public WeatherIcon() => this.Drawn();
    public WeatherIcon(Sky sky, bool isDay, double size) : this() { Set(sky, isDay); Width = Height = size; }

    public void Set(Sky sky, bool isDay)
    {
        (_sky, _isDay) = (sky, isDay);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth, ActualHeight) / 24;
        dc.PushTransform(new ScaleTransform(scale, scale));
        var cloud = Theme.IsLight ? Color(0x92, 0x99, 0xA8) : Color(0xD5, 0xD8, 0xE0);
        switch (_sky)
        {
            case Sky.Clear:
                if (_isDay) DrawSun(dc, 12, 12, 4.8);
                else dc.DrawGeometry(cloud, null, Moon);
                break;
            case Sky.PartlyCloudy:
                if (_isDay) DrawSun(dc, 16.4, 8, 3.7);
                else At(dc, 9.5, -1.5, 0.62, () => dc.DrawGeometry(cloud, null, Moon));
                At(dc, 0, 5.2, 0.82, () => dc.DrawGeometry(cloud, null, Cloud));
                break;
            case Sky.Cloudy:
                dc.DrawGeometry(cloud, null, Cloud);
                break;
            default:
                At(dc, 0, _sky == Sky.Storm ? -3.4 : -2.6, 1, () => dc.DrawGeometry(cloud, null, Cloud));
                DrawBelow(dc, cloud);
                break;
        }
        dc.Pop();
    }

    private void DrawBelow(DrawingContext dc, Brush cloud)
    {
        var pen = new Pen(_sky == Sky.Fog ? cloud : Rain, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        switch (_sky)
        {
            case Sky.Storm: dc.DrawGeometry(Sun, null, Bolt); break;
            case Sky.Snow: foreach (double x in new[] { 7.5, 12, 16.5 }) dc.DrawEllipse(cloud, null, new(x, x == 12 ? 21.6 : 19.8), 1.2, 1.2); break;
            case Sky.Fog: dc.DrawLine(pen, new(5.5, 19.3), new(18.5, 19.3)); dc.DrawLine(pen, new(8, 22.3), new(16, 22.3)); break;
            case Sky.Drizzle: foreach (double x in new[] { 9.5, 14.5 }) dc.DrawLine(pen, new(x, 19), new(x - 0.8, 21)); break;
            default: foreach (double x in new[] { 8.2, 12.6, 17 }) dc.DrawLine(pen, new(x, 18.9), new(x - 1.5, 22.6)); break;
        }
    }

    private static void DrawSun(DrawingContext dc, double x, double y, double radius)
    {
        dc.DrawEllipse(Sun, null, new(x, y), radius, radius);
        var pen = new Pen(Sun, radius * 0.38) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4, from = radius * 1.55, to = radius * 2.05;
            dc.DrawLine(pen, new(x + from * Math.Cos(a), y + from * Math.Sin(a)), new(x + to * Math.Cos(a), y + to * Math.Sin(a)));
        }
    }

    private static void At(DrawingContext dc, double x, double y, double scale, Action draw)
    {
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        draw();
        dc.Pop();
    }

    private static Geometry Frozen(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }
    private static Brush Color(byte r, byte g, byte b) { var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
}
