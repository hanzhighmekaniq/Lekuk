using System.Windows;
using System.Windows.Media;

namespace Lekuk.App.Docking;

/// <summary>Alas Dock dan bar atas: kaca dari wallpaper yang diburamkan, atau warna polos.</summary>
public sealed class DockPlate : FrameworkElement
{
    private Rect _area;
    private ImageSource? _glass;
    private Rect _screen;
    private double _corner;
    private Brush _tint = Brushes.Transparent;
    private Pen? _outer, _inner;

    public DockPlate() => IsHitTestVisible = false;

    /// <param name="glass">Null berarti polos.</param>
    /// <param name="opacity">Kepekatan warna di atas kaca, atau seluruh alasnya bila polos; 0 sampai 100.</param>
    public void Dress(ImageSource? glass, bool light, int opacity, double corner, bool border) =>
        Dress(glass, light ? Color.FromRgb(0xFA, 0xFA, 0xFC) : Color.FromRgb(0x12, 0x12, 0x15), light, opacity, corner, border);

    public void Dress(ImageSource? glass, Color tint, bool light, int opacity, double corner, bool border)
    {
        (_glass, _corner) = (glass, corner);
        tint.A = (byte)Math.Round(255 * opacity / 100.0);
        _tint = Frozen(tint);
        // Dua garis tipis: gelap di luar supaya lepas dari latar terang, terang di dalam seperti tepi kaca.
        _outer = border ? new Pen(Frozen(Color.FromArgb(light ? (byte)0x26 : (byte)0x5C, 0, 0, 0)), 1) : null;
        _inner = border ? new Pen(Frozen(Color.FromArgb(light ? (byte)0x8C : (byte)0x2E, 0xFF, 0xFF, 0xFF)), 1) : null;
        InvalidateVisual();
    }

    /// <param name="screen">Letak layar menurut jendela ini, supaya kaca tepat di atas wallpaper aslinya.</param>
    public void Move(Rect area, Rect screen)
    {
        if (_area == area && _screen == screen) return;
        (_area, _screen) = (area, screen);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_area.Width <= 0 || _area.Height <= 0) return;
        double corner = Math.Min(_corner, _area.Height / 2);
        if (_glass is not null)
        {
            dc.PushClip(new RectangleGeometry(_area, corner, corner));
            dc.DrawImage(_glass, _screen);
            dc.Pop();
        }
        dc.DrawRoundedRectangle(_tint, null, _area, corner, corner);
        if (_outer is not null && corner > 0) dc.DrawRoundedRectangle(null, _outer, Inset(-0.5), corner + 0.5, corner + 0.5);
        if (_inner is not null) dc.DrawRoundedRectangle(null, _inner, Inset(0.5), Math.Max(0, corner - 0.5), Math.Max(0, corner - 0.5));

        Rect Inset(double by) => new(_area.X + by, _area.Y + by, Math.Max(0, _area.Width - by * 2), Math.Max(0, _area.Height - by * 2));
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
