using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Lekuk.App.Ui;

/// <summary>Baris atau daftar yang digeser dengan klik tahan atau roda mouse.</summary>
public sealed class SideScroll : Animatable
{
    /// <summary>Satu gerigi roda kira-kira satu ikon. Roda yang diputar cepat tetap pelan, karena tujuannya tidak boleh lebih jauh dari dua ikon atau empat kartu.</summary>
    private const double Slack = 5;
    private static readonly IEasingFunction Smooth = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly DependencyProperty OffsetProperty = DependencyProperty.Register("Offset", typeof(double), typeof(SideScroll),
        new PropertyMetadata(0.0, (d, e) => { if (d is SideScroll { _target: not null } me) me.Scroll((double)e.NewValue); }));

    private readonly ScrollViewer _row;
    private readonly double _step;
    private readonly bool _vertical;
    private double Offset => _vertical ? _row.VerticalOffset : _row.HorizontalOffset;
    private double Limit => _vertical ? _row.ScrollableHeight : _row.ScrollableWidth;
    private void Scroll(double offset)
    {
        if (_vertical) _row.ScrollToVerticalOffset(offset); else _row.ScrollToHorizontalOffset(offset);
    }
    private (double Pointer, double Offset)? _press;
    private double? _target;
    private int _turn;
    private bool _dragging;

    public SideScroll(ScrollViewer row, bool vertical = false, double step = 40)
    {
        (_row, _vertical, _step) = (row, vertical, step);
        double Pointer(MouseEventArgs e) => vertical ? e.GetPosition(row).Y : e.GetPosition(row).X;
        row.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // Pegangan bilah gulir tetap dikendalikan ScrollViewer.
            if (vertical && e.GetPosition(row).X >= row.ViewportWidth) { Stop(); return; }
            Press(Pointer(e));
        };
        // Tombol sudah menangani kliknya sendiri. Yang sampai ke sini klik di sela-selanya, yang tidak boleh ikut menggeser notch.
        row.MouseLeftButtonDown += (_, e) => e.Handled = Limit > 0;
        row.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) { Release(); return; }
            if (!DragTo(Pointer(e))) return;
            // Tombol yang tertekan kehilangan mouse, jadi menggeser tidak ikut membuka halamannya.
            if (!row.IsMouseCaptured) row.CaptureMouse();
            e.Handled = true;
        };
        row.PreviewMouseLeftButtonUp += (_, e) => e.Handled = Release();
        row.LostMouseCapture += (_, e) => { if (e.OriginalSource == row) Release(); };
        row.PreviewMouseWheel += (_, e) => { Wheel(-e.Delta); e.Handled = true; };
    }

    internal void Press(double pointer)
    {
        Stop();
        _press = (pointer, Offset);
    }

    /// <returns>Baris sedang digeser, bukan sekadar diklik.</returns>
    internal bool DragTo(double pointer)
    {
        if (_press is not { } from || Limit <= 0) return false;
        if (!_dragging && Math.Abs(pointer - from.Pointer) < Slack) return false;
        _dragging = true;
        Scroll(from.Offset - (pointer - from.Pointer));
        return true;
    }

    /// <returns>Baris baru saja digeser, jadi lepasnya tombol mouse bukan klik.</returns>
    internal bool Release()
    {
        bool dragged = _dragging;
        (_press, _dragging) = (null, false);
        if (_row.IsMouseCaptured) _row.ReleaseMouseCapture();
        return dragged;
    }

    /// <param name="delta">Satuan roda Windows, 120 untuk satu gerigi; positif ke kanan.</param>
    internal void Wheel(double delta)
    {
        if (_dragging || Limit <= 0) return;
        double now = Offset, ahead = _step * (_vertical ? 4 : 2);
        double to = Math.Clamp((_target ?? now) + delta / 120 * _step, Math.Max(0, now - ahead), Math.Min(Limit, now + ahead));
        if (to == _target) return;
        _target = to;
        int turn = ++_turn;
        this.Play(OffsetProperty, to, _vertical ? 240 : 420, Smooth, now, () => { if (turn == _turn) _target = null; });
    }

    private void Stop()
    {
        _turn++;
        _target = null;
        BeginAnimation(OffsetProperty, null);
    }

    protected override Freezable CreateInstanceCore() => new SideScroll(_row, _vertical, _step);
}
