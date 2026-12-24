using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Lekuk.App.Ui;

/// <summary>Baris yang digeser ke samping: dengan klik tahan seperti di ponsel, atau dengan roda mouse yang meluncur pelan.</summary>
public sealed class SideScroll : Animatable
{
    /// <summary>Satu gerigi roda kira-kira satu ikon. Roda yang diputar cepat tetap pelan, karena tujuannya tidak boleh lebih jauh dari <see cref="Ahead"/>.</summary>
    private const double Step = 40, Ahead = 80, Glide = 420, Slack = 5;
    private static readonly IEasingFunction Smooth = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly DependencyProperty OffsetProperty = DependencyProperty.Register("Offset", typeof(double), typeof(SideScroll),
        new PropertyMetadata(0.0, (d, e) => { if (d is SideScroll { _target: not null } me) me._row.ScrollToHorizontalOffset((double)e.NewValue); }));

    private readonly ScrollViewer _row;
    private (double Pointer, double Offset)? _press;
    private double? _target;
    private int _turn;
    private bool _dragging;

    public SideScroll(ScrollViewer row)
    {
        _row = row;
        row.PreviewMouseLeftButtonDown += (_, e) => Press(e.GetPosition(row).X);
        // Tombol sudah menangani kliknya sendiri. Yang sampai ke sini klik di sela-selanya, yang tidak boleh ikut menggeser notch.
        row.MouseLeftButtonDown += (_, e) => e.Handled = row.ScrollableWidth > 0;
        row.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) { Release(); return; }
            if (!DragTo(e.GetPosition(row).X)) return;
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
        _press = (pointer, _row.HorizontalOffset);
    }

    /// <returns>Baris sedang digeser, bukan sekadar diklik.</returns>
    internal bool DragTo(double pointer)
    {
        if (_press is not { } from || _row.ScrollableWidth <= 0) return false;
        if (!_dragging && Math.Abs(pointer - from.Pointer) < Slack) return false;
        _dragging = true;
        _row.ScrollToHorizontalOffset(from.Offset - (pointer - from.Pointer));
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
        if (_dragging || _row.ScrollableWidth <= 0) return;
        double now = _row.HorizontalOffset;
        double to = Math.Clamp((_target ?? now) + delta / 120 * Step, Math.Max(0, now - Ahead), Math.Min(_row.ScrollableWidth, now + Ahead));
        if (to == _target) return;
        _target = to;
        int turn = ++_turn;
        this.Play(OffsetProperty, to, Glide, Smooth, now, () => { if (turn == _turn) _target = null; });
    }

    private void Stop()
    {
        _turn++;
        _target = null;
        BeginAnimation(OffsetProperty, null);
    }

    protected override Freezable CreateInstanceCore() => new SideScroll(_row);
}
