using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Layar beku di satu monitor: seret untuk memilih area, klik untuk jendela, Enter untuk seluruh layar.</summary>
public sealed class CaptureOverlay : Window
{
    private readonly ScreenRect _monitor;
    private readonly IReadOnlyList<ScreenRect> _windows;
    private readonly Action<ScreenRect?> _done;
    private readonly Shade _shade = new();
    private readonly Border _hint;
    private Point? _start;
    private bool _finished;

    public CaptureOverlay(BitmapSource image, ScreenRect monitor, IReadOnlyList<ScreenRect> windows, Action<ScreenRect?> done, string? hint = null)
    {
        (_monitor, _windows, _done) = (monitor, windows, done);
        (Title, WindowStyle, ResizeMode, ShowInTaskbar, Topmost, Cursor, Background) =
            (T("Pilih area layar"), WindowStyle.None, ResizeMode.NoResize, false, true, Cursors.Cross, Brushes.Black);
        (WindowStartupLocation, Left, Top, Width, Height) = (WindowStartupLocation.Manual, -32000, -32000, 10, 10);
        SetResourceReference(FontFamilyProperty, "TextFont");

        var text = Make.Text(hint ?? T("Seret untuk memilih area, klik untuk satu jendela, Enter untuk seluruh layar, Esc untuk batal."), null, 13);
        text.Foreground = Brushes.White;
        _hint = new()
        {
            Child = text, Padding = new Thickness(16, 9, 16, 9), CornerRadius = new CornerRadius(18), Margin = new Thickness(0, 60, 0, 0), IsHitTestVisible = false,
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x08, 0x08, 0x0A)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
        };
        var root = new Grid();
        root.Children.Add(new Image { Source = image, Stretch = Stretch.Fill });
        root.Children.Add(_shade);
        root.Children.Add(_hint);
        Content = root;

        SourceInitialized += (_, _) => ScreenCapture.Cover(new WindowInteropHelper(this).Handle, monitor);
        MouseLeftButtonDown += (_, e) => { CaptureMouse(); Begin(e.GetPosition(this)); };
        MouseMove += (_, e) => MoveTo(e.GetPosition(this));
        MouseLeftButtonUp += (_, e) => { ReleaseMouseCapture(); End(e.GetPosition(this)); };
        MouseRightButtonUp += (_, _) => Finish(null);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Finish(null);
            else if (e.Key == Key.Enter) Finish(_monitor);
        };
        // Beralih ke jendela lain berarti batal, supaya layar beku tidak pernah tertinggal.
        Deactivated += (_, _) => Dispatcher.BeginInvoke(() => { if (!_finished && Application.Current.Windows.OfType<CaptureOverlay>().All(w => !w.IsActive)) Finish(null); });
    }

    public void Begin(Point at) => _start = at;

    public void MoveTo(Point at)
    {
        bool dragging = _start is { } s && (Math.Abs(at.X - s.X) > 4 || Math.Abs(at.Y - s.Y) > 4);
        _hint.Show(!dragging);
        if (_start is not null && !dragging) return;
        var chosen = dragging ? ToPixels(new Rect(_start!.Value, at)) : WindowAt(at);
        _shade.Set(chosen is { } r ? ToView(r) : null, dragging && chosen is { } d ? $"{d.Width} × {d.Height}" : "");
    }

    public void End(Point at)
    {
        if (_start is not { } start) return;
        _start = null;
        bool dragged = Math.Abs(at.X - start.X) > 4 && Math.Abs(at.Y - start.Y) > 4;
        Finish(dragged ? ToPixels(new Rect(start, at)) : WindowAt(at) ?? _monitor);
    }

    private void Finish(ScreenRect? area)
    {
        if (_finished) return;
        _finished = true;
        _done(area);
    }

    private double Scale => _monitor.Width / Math.Max(1, ActualWidth);

    private ScreenRect ToPixels(Rect r)
    {
        int left = Math.Clamp((int)Math.Round(r.Left * Scale), 0, _monitor.Width), top = Math.Clamp((int)Math.Round(r.Top * Scale), 0, _monitor.Height);
        int right = Math.Clamp((int)Math.Round(r.Right * Scale), 0, _monitor.Width), bottom = Math.Clamp((int)Math.Round(r.Bottom * Scale), 0, _monitor.Height);
        return new(_monitor.Left + left, _monitor.Top + top, right - left, bottom - top);
    }

    private Rect ToView(ScreenRect r) => new((r.Left - _monitor.Left) / Scale, (r.Top - _monitor.Top) / Scale, r.Width / Scale, r.Height / Scale);

    private ScreenRect? WindowAt(Point at)
    {
        int x = _monitor.Left + (int)(at.X * Scale), y = _monitor.Top + (int)(at.Y * Scale);
        foreach (var w in _windows)
        {
            if (!w.Contains(x, y)) continue;
            int left = Math.Max(w.Left, _monitor.Left), top = Math.Max(w.Top, _monitor.Top);
            return new(left, top, Math.Min(w.Left + w.Width, _monitor.Left + _monitor.Width) - left, Math.Min(w.Top + w.Height, _monitor.Top + _monitor.Height) - top);
        }
        return null;
    }

    /// <summary>Lapisan gelap dengan lubang pada bagian yang dipilih.</summary>
    private sealed class Shade : FrameworkElement
    {
        private static readonly Brush Dim = Frozen(Color.FromArgb(0x80, 0, 0, 0)), Label = Frozen(Color.FromArgb(0xE6, 0x08, 0x08, 0x0A));
        private Rect? _hole;
        private string _text = "";

        public void Set(Rect? hole, string text)
        {
            if (_hole == hole && _text == text) return;
            (_hole, _text) = (hole, text);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var all = new Rect(RenderSize);
            if (_hole is not { } hole) { dc.DrawRectangle(Dim, null, all); return; }
            dc.DrawGeometry(Dim, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(hole)));
            dc.DrawRectangle(null, new Pen(Theme.Accent, 2), hole);
            if (_text.Length == 0) return;
            var text = new FormattedText(_text, Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI Variable Text"), 12.5, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double x = Math.Clamp(hole.Right - text.Width - 16, 4, all.Width - text.Width - 20), y = hole.Bottom + 8 + 24 > all.Height ? hole.Bottom - 32 : hole.Bottom + 8;
            dc.DrawRoundedRectangle(Label, null, new Rect(x, y, text.Width + 16, 24), 12, 12);
            dc.DrawText(text, new Point(x + 8, y + 12 - text.Height / 2));
        }

        private static Brush Frozen(Color color) { var b = new SolidColorBrush(color); b.Freeze(); return b; }
    }
}
