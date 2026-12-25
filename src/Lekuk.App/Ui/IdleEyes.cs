using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>Sepasang mata yang mengikuti mouse, berkedip, dan terpejam saat pengguna mengetik kata sandi.</summary>
/// <remarks>Letak mouse dibaca cepat hanya selama mouse bergerak; setelah diam, cukup beberapa kali sedetik dan tidak ada yang digambar.</remarks>
public sealed class IdleEyes : FrameworkElement
{
    private static readonly DependencyProperty LidProperty = Animated("Lid", 1), ShutProperty = Animated("Shut", 0);
    private static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(30), Slow = TimeSpan.FromMilliseconds(140);
    private static readonly Brush White = Frozen(new SolidColorBrush(Colors.White));
    private static readonly Brush Halo = Frozen(new RadialGradientBrush([new(Color.FromArgb(150, 120, 190, 255), 0), new(Color.FromArgb(84, 80, 160, 255), 0.45), new(Color.FromArgb(0, 60, 140, 255), 1)]));

    private readonly DispatcherTimer _look = new(DispatcherPriority.Input) { Interval = Slow };
    private readonly Random _random = new();
    private (int X, int Y) _mouse;
    private (double X, double Y) _sight, _wander;
    private long _drawn, _moved = Stopwatch.GetTimestamp();
    private DateTime _blinkAt = DateTime.Now.AddSeconds(2), _wanderUntil, _wanderAt = DateTime.Now.AddSeconds(6);
    private bool _on, _follows = true, _shy;
    private EyeStyle _style = EyeStyle.Glow;

    public IdleEyes()
    {
        this.Drawn();
        (Width, Height) = (66, 28);
        _look.Tick += (_, _) => Look();
        IsVisibleChanged += (_, _) => Run();
    }

    public bool IsOn { get => _on; set { if (_on == value) return; _on = value; Run(); } }
    public bool Follows { get => _follows; set => _follows = value; }
    public EyeStyle Shape
    {
        get => _style;
        set { if (_style == value) return; _style = value; Width = value == EyeStyle.Glow ? 66 : 40; InvalidateVisual(); }
    }

    /// <summary>Terpejam, dan tidak mengintip.</summary>
    public bool IsShut
    {
        get => _shy;
        set
        {
            if (_shy == value) return;
            _shy = value;
            this.Play(ShutProperty, value ? 1 : 0, value ? 170 : 260, new CubicEase());
        }
    }

    /// <summary>Pengganti letak mouse, untuk mengukur bebannya.</summary>
    internal Func<(int X, int Y)>? Mouse { get; set; }

    /// <summary>Arah pandang tertentu, untuk pemeriksa tampilan.</summary>
    internal void Face(double x, double y)
    {
        _sight = (x, y);
        InvalidateVisual();
    }

    private void Run()
    {
        _look.IsEnabled = _on && IsVisible && Motion.IsOn;
        (_drawn, _look.Interval) = (Stopwatch.GetTimestamp(), Slow);
    }

    private void Look()
    {
        var now = DateTime.Now;
        double passed = Math.Min(0.2, Stopwatch.GetElapsedTime(_drawn).TotalSeconds);
        _drawn = Stopwatch.GetTimestamp();
        if (_shy) { _look.Interval = Slow; return; }
        if (now >= _blinkAt)
        {
            // Sesekali berkedip dua kali, seperti mata sungguhan.
            _blinkAt = now.AddSeconds(_random.Next(5) == 0 ? 0.32 : 2.6 + _random.NextDouble() * 4.5);
            this.Play(LidProperty, new DoubleAnimation(0.06, TimeSpan.FromMilliseconds(78)) { AutoReverse = true, EasingFunction = new CubicEase() });
        }

        var mouse = Mouse?.Invoke() ?? DisplayInfo.Cursor();
        if (mouse != _mouse) (_mouse, _moved, _wanderAt) = (mouse, Stopwatch.GetTimestamp(), now.AddSeconds(5 + _random.NextDouble() * 5));
        bool still = Stopwatch.GetElapsedTime(_moved) > TimeSpan.FromSeconds(1);
        // Mouse yang lama diam membuatnya melihat-lihat sebentar.
        if ((still || !_follows) && now >= _wanderAt)
        {
            _wander = (_random.NextDouble() * 1.7 - 0.85, _random.NextDouble() * 1.1 - 0.35);
            _wanderUntil = now.AddSeconds(0.9 + _random.NextDouble() * 1.3);
            _wanderAt = _wanderUntil.AddSeconds(4 + _random.NextDouble() * 6);
        }
        var goal = now < _wanderUntil && (still || !_follows) ? _wander : _follows ? Toward(mouse) : default;
        double share = 1 - Math.Exp(-passed / 0.075), dx = goal.X - _sight.X, dy = goal.Y - _sight.Y;
        bool settled = Math.Abs(dx) < 0.012 && Math.Abs(dy) < 0.012;
        _look.Interval = settled && still ? Slow : Quick;
        if (settled) return;
        _sight = (_sight.X + dx * share, _sight.Y + dy * share);
        InvalidateVisual();
    }

    // Makin jauh mouse-nya makin penuh lirikannya, tetapi tidak pernah tersentak ke ujung.
    private (double X, double Y) Toward((int X, int Y) mouse)
    {
        var here = PointToScreen(new Point(ActualWidth / 2, ActualHeight / 2));
        double dx = mouse.X - here.X, dy = mouse.Y - here.Y;
        return (dx / (Math.Abs(dx) + 190), dy / (Math.Abs(dy) + 170));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double lid = (double)GetValue(LidProperty), shut = (double)GetValue(ShutProperty);
        bool glow = _style == EyeStyle.Glow;
        var ink = glow && !Theme.IsLight ? White : (Brush)FindResource("Fg");
        var (x, y) = (_sight.X * (1 - shut), _sight.Y * (1 - shut));
        double open = Math.Max(0, lid * (1 - shut * 1.15));
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        for (int side = -1; side <= 1; side += 2)
        {
            // Mata yang lebih dekat ke arah pandang sedikit membesar, jadi wajahnya terasa menoleh.
            double near = 1 + side * x * 0.1;
            var at = glow ? new Point(middle.X + side * 12 + x * 9, middle.Y + y * 3.6) : new Point(middle.X + side * 9, middle.Y);
            if (glow && !Theme.IsLight) dc.DrawEllipse(Halo, null, at, 13.5 * near, 14 * (0.45 + 0.55 * open));
            if (shut > 0.6)
            {
                Closed(dc, ink, at, glow ? 5.6 : 5.4, Math.Clamp((shut - 0.6) / 0.4, 0, 1));
                continue;
            }
            if (glow) { dc.DrawRoundedRectangle(ink, null, Around(at, 4.7 * near, Math.Max(0.8, 7.4 * near * open)), 4.7, 5.6); continue; }
            dc.DrawEllipse(ink, null, at, 5.4, Math.Max(0.7, 6.6 * open));
            if (open > 0.4) dc.DrawEllipse((Brush)FindResource("Surface"), null, new Point(at.X + x * 2.3, at.Y + y * 2.8), 2.7, 2.7 * open);
        }
    }

    private static Rect Around(Point at, double x, double y) => new(at.X - x, at.Y - y, x * 2, y * 2);

    /// <summary>Kelopak tertutup sebagai lengkung ke bawah.</summary>
    private static void Closed(DrawingContext dc, Brush ink, Point at, double half, double drop)
    {
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(new Point(at.X - half, at.Y), false, false);
            c.QuadraticBezierTo(new Point(at.X, at.Y + 6.4 * drop), new Point(at.X + half, at.Y), true, true);
        }
        line.Freeze();
        dc.DrawGeometry(null, new Pen(ink, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
    }

    private static Brush Frozen(Brush brush) { brush.Freeze(); return brush; }

    private static DependencyProperty Animated(string name, double initial) =>
        DependencyProperty.Register(name, typeof(double), typeof(IdleEyes), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));
}
