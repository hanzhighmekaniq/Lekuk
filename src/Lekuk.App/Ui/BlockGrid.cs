using System.Windows;
using System.Windows.Media;

namespace Lekuk.App.Ui;

/// <summary>Waktu sebagai kotak-kotak kecil yang terisi satu per satu, satu kotak untuk tiap menit.</summary>
public sealed class BlockGrid : FrameworkElement
{
    private const int Most = 64;
    private double _done;
    private int _count = 1;
    private Brush _on = Brushes.White, _off = Brushes.Gray;

    /// <param name="done">Bagian yang sudah berlalu, 0 sampai 1.</param>
    /// <param name="minutes">Lama seluruhnya; di atas satu jam, satu kotak mewakili beberapa menit.</param>
    public void Set(double done, double minutes, Brush on, Brush off)
    {
        int count = Math.Max(1, (int)Math.Ceiling(minutes));
        while (count > Most) count = (count + 1) / 2;
        // Cukup digambar ulang saat perubahannya terlihat.
        done = Math.Round(Math.Clamp(done, 0, 1) * count * 20) / 20 / count;
        if (done == _done && count == _count && on == _on && off == _off) return;
        (_done, _count, _on, _off) = (done, count, on, off);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double side = Math.Min(ActualWidth, ActualHeight);
        int columns = (int)Math.Ceiling(Math.Sqrt(_count)), rows = (_count + columns - 1) / columns;
        double step = side / columns, gap = Math.Max(2, step * 0.2), size = (side - gap * (columns - 1)) / columns, corner = Math.Max(1.5, size * 0.24), top = (ActualHeight - rows * (size + gap) + gap) / 2;
        for (int i = 0; i < _count; i++)
        {
            var box = new Rect(i % columns * (size + gap), top + i / columns * (size + gap), size, size);
            dc.DrawRoundedRectangle(_off, null, box, corner, corner);
            double filled = Math.Clamp(_done * _count - i, 0, 1);
            if (filled <= 0) continue;
            // Kotak yang sedang berjalan terisi dari bawah.
            dc.PushClip(new RectangleGeometry(new Rect(box.X, box.Bottom - size * filled, size, size * filled)));
            dc.DrawRoundedRectangle(_on, null, box, corner, corner);
            dc.Pop();
        }
    }
}
