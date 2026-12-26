using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Lekuk.Core;

namespace Lekuk.App.Ui;

/// <summary>Baris daftar yang bisa ditahan lalu digeser untuk mengubah urutan. Baris lain menepi selama digeser.</summary>
internal sealed class RowSorter
{
    private const double Slack = 12, Edge = 56;
    private static readonly IEasingFunction Glide = new CubicEase { EasingMode = EasingMode.EaseOut };
    private readonly Panel _panel;
    private readonly ScrollViewer _scroll;
    private readonly Action<int, int> _move;
    private readonly List<Row> _rows = [];
    private double[] _heights = [];
    private Row? _held;
    private Window? _window;
    private double _grab;
    private int _from, _to;
    private bool _lifted, _landing;

    private sealed class Row(Border box)
    {
        public readonly Border Box = box;
        public readonly TranslateTransform Place = new();
        public readonly ScaleTransform Size = new();
        public double Goal;
    }

    /// <param name="move">Dipanggil dengan urutan asal dan tujuan setelah barisnya dilepas.</param>
    public RowSorter(Panel panel, ScrollViewer scroll, Action<int, int> move) => (_panel, _scroll, _move) = (panel, scroll, move);

    public void Add(Border box, RowGrip grip)
    {
        var row = new Row(box);
        int index = _rows.Count;
        _rows.Add(row);
        box.RenderTransform = new TransformGroup { Children = { row.Size, row.Place } };
        box.RenderTransformOrigin = new(0.5, 0.5);
        box.Background = Brushes.Transparent; // sela di antara tulisan juga bisa dipegang
        // Sakelar dan tombol di baris ini menangani kliknya sendiri, jadi tidak pernah sampai ke sini.
        box.MouseLeftButtonDown += (_, e) => { if (Hold(row, e.GetPosition(_panel).Y) && !box.CaptureMouse()) Drop(false); };
        box.MouseMove += (_, e) => { if (_held == row && box.IsMouseCaptured) Drag(e.GetPosition(_panel).Y); };
        box.MouseLeftButtonUp += (_, _) => Drop(true);
        box.LostMouseCapture += (_, _) => Drop(false);
        grip.Moved += to =>
        {
            int goal = Math.Clamp(to switch { int.MinValue => 0, int.MaxValue => _rows.Count - 1, _ => index + to }, 0, _rows.Count - 1);
            if (_held is null && goal != index) _move(index, goal);
        };
    }

    private bool Hold(Row row, double y)
    {
        if (_held is not null || _rows.Count < 2) return false;
        (_held, _grab, _lifted, _landing) = (row, y, false, false);
        _from = _to = _rows.IndexOf(row);
        _heights = [.. _rows.Select(r => r.Box.ActualHeight)];
        return true;
    }

    /// <summary>Untuk pemeriksa tampilan, yang tidak menggerakkan mouse.</summary>
    internal void Hold(int index) => Hold(_rows[index], 0);

    internal void Drag(double y)
    {
        if (_held is not { } row || _landing) return;
        double shift = y - _grab;
        if (!_lifted)
        {
            if (Math.Abs(shift) < SystemParameters.MinimumVerticalDragDistance) return;
            Lift(row);
        }
        shift = Math.Clamp(shift, Reorder.Travel(_heights, _from, 0) - Slack, Reorder.Travel(_heights, _from, _rows.Count - 1) + Slack);
        row.Place.Y = shift;
        _to = Reorder.Slot(_heights, _from, shift);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (i == _from) continue;
            double goal = i > _from && i <= _to ? -_heights[_from] : i < _from && i >= _to ? _heights[_from] : 0;
            if (goal == _rows[i].Goal) continue;
            _rows[i].Goal = goal;
            _rows[i].Place.Play(TranslateTransform.YProperty, goal, 190, Glide);
        }
    }

    private void Lift(Row row)
    {
        _lifted = true;
        var box = row.Box;
        row.Place.BeginAnimation(TranslateTransform.YProperty, null); // sisa menepi dari geseran sebelumnya
        // Isinya tidak bergeser: jarak dalam yang ditambahkan sama dengan jarak luar yang dikurangi.
        (box.Margin, box.Padding, box.CornerRadius) = (new(-10, 0, -10, 0), new(10, 0, 10, 0), new(10));
        box.SetResourceReference(Border.BackgroundProperty, "MenuFill");
        box.BorderBrush = Brushes.Transparent;
        box.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.35 };
        Panel.SetZIndex(box, 1);
        row.Size.Play(ScaleTransform.ScaleXProperty, 1.012, 130, Glide);
        row.Size.Play(ScaleTransform.ScaleYProperty, 1.04, 130, Glide);
        if (box.IsMouseCaptured) Mouse.OverrideCursor = Cursors.SizeNS;
        CompositionTarget.Rendering += OnFrame;
        if ((_window = Window.GetWindow(box)) is not null) _window.PreviewKeyDown += OnKey;
    }

    // Mendekati tepi jendela menggulir daftarnya, supaya baris bisa dibawa ke bagian yang belum terlihat.
    private void OnFrame(object? sender, EventArgs e)
    {
        if (_held is not { } row || !row.Box.IsMouseCaptured) return;
        double y = Mouse.GetPosition(_scroll).Y;
        double pull = y < Edge ? y - Edge : y > _scroll.ViewportHeight - Edge ? y - _scroll.ViewportHeight + Edge : 0;
        if (pull != 0) _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + Math.Clamp(pull / 6, -12, 12));
        Drag(Mouse.GetPosition(_panel).Y);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Drop(false);
    }

    /// <param name="keep">Salah berarti batal dan kembali ke tempat asal.</param>
    internal void Drop(bool keep)
    {
        if (_held is not { } row || _landing) return;
        _landing = true;
        CompositionTarget.Rendering -= OnFrame;
        if (_window is not null) _window.PreviewKeyDown -= OnKey;
        _window = null;
        if (_lifted && Mouse.OverrideCursor == Cursors.SizeNS) Mouse.OverrideCursor = null;
        row.Box.ReleaseMouseCapture();
        if (!_lifted) { _held = null; return; }
        if (!keep)
        {
            _to = _from;
            foreach (var other in _rows) if (other != row && other.Goal != 0) { other.Goal = 0; other.Place.Play(TranslateTransform.YProperty, 0, 170, Glide); }
        }
        row.Size.Play(ScaleTransform.ScaleXProperty, 1, 170, Glide);
        row.Size.Play(ScaleTransform.ScaleYProperty, 1, 170, Glide);
        row.Place.Play(TranslateTransform.YProperty, Reorder.Travel(_heights, _from, _to), 170, Glide, from: row.Place.Y, done: () =>
        {
            _held = null;
            // Halamannya dibangun ulang setelah urutannya tersimpan, jadi hanya yang batal yang perlu dirapikan.
            if (_to != _from) { _move(_from, _to); return; }
            row.Place.BeginAnimation(TranslateTransform.YProperty, null);
            row.Place.Y = 0;
            var box = row.Box;
            (box.Margin, box.Padding, box.CornerRadius, box.Effect, box.Background) = (default, default, default, null, Brushes.Transparent);
            box.SetResourceReference(Border.BorderBrushProperty, "Hairline");
            Panel.SetZIndex(box, 0);
        });
    }
}

/// <summary>Pegangan enam titik di kiri baris. Dengan keyboard, barisnya dipindah memakai tombol panah.</summary>
internal sealed class RowGrip : Control
{
    /// <summary>Jumlah langkah, atau int.MinValue dan int.MaxValue untuk ujung daftar.</summary>
    public event Action<int>? Moved;

    public RowGrip()
    {
        (Width, Height, Margin, VerticalAlignment) = (18, 26, new(-4, 0, 9, 0), VerticalAlignment.Center);
        (Focusable, IsTabStop, Cursor) = (true, true, Cursors.SizeNS);
        SetResourceReference(ForegroundProperty, "Muted");
        SetResourceReference(FocusVisualStyleProperty, "SettingsFocus");
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        dc.PushOpacity(IsMouseOver ? 1 : 0.6);
        for (int i = 0; i < 6; i++)
            dc.DrawEllipse(Foreground, null, new Point(ActualWidth / 2 + (i % 2 == 0 ? -2.75 : 2.75), ActualHeight / 2 + (i / 2 - 1) * 5.5), 1.4, 1.4);
        dc.Pop();
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int? step = e.Key switch { Key.Up => -1, Key.Down => 1, Key.Home => int.MinValue, Key.End => int.MaxValue, _ => null };
        if (step is null) return;
        e.Handled = true;
        Moved?.Invoke(step.Value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
