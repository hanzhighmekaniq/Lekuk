using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>Sepasang mata yang berkedip dan sesekali melirik ke mouse. Diam total di antara dua gerakan.</summary>
public sealed class IdleEyes : FrameworkElement
{
    private static readonly DependencyProperty SightXProperty = Animated("SightX", 0), SightYProperty = Animated("SightY", 0), LidProperty = Animated("Lid", 1);
    private readonly DispatcherTimer _next = new(DispatcherPriority.Background);
    private readonly Random _random = new();
    private DateTime _blinkAt;

    public IdleEyes()
    {
        this.Drawn();
        (Width, Height) = (34, 16);
        _next.Tick += (_, _) => Move();
        IsVisibleChanged += (_, _) => Run();
    }

    private bool _on;
    public bool IsOn { get => _on; set { if (_on == value) return; _on = value; Run(); } }

    private void Run()
    {
        _next.IsEnabled = _on && IsVisible && SystemParameters.ClientAreaAnimation;
        if (_next.IsEnabled) _next.Interval = TimeSpan.FromSeconds(1);
    }

    private void Move()
    {
        _next.Interval = TimeSpan.FromSeconds(1.2 + _random.NextDouble() * 2.6);
        if (DateTime.Now >= _blinkAt)
        {
            _blinkAt = DateTime.Now.AddSeconds(3 + _random.NextDouble() * 5);
            Start(LidProperty, 0.08, 90, true);
        }
        if (_random.Next(3) == 0) { Look(0, 0); return; }
        if (_random.Next(4) == 0) { Look(_random.NextDouble() * 2 - 1, _random.NextDouble() * 1.2 - 0.6); return; }
        var (x, y) = DisplayInfo.Cursor();
        var here = PointToScreen(new Point(ActualWidth / 2, ActualHeight / 2));
        double dx = x - here.X, dy = y - here.Y, far = Math.Max(1, Math.Sqrt(dx * dx + dy * dy)), reach = Math.Min(1, far / 160);
        Look(dx / far * reach, dy / far * reach);
    }

    private void Look(double x, double y)
    {
        Start(SightXProperty, x, 190);
        Start(SightYProperty, y, 190);
    }

    private void Start(DependencyProperty property, double to, double milliseconds, bool back = false)
    {
        var move = new DoubleAnimation(to, TimeSpan.FromMilliseconds(milliseconds)) { AutoReverse = back, EasingFunction = new CubicEase() };
        Timeline.SetDesiredFrameRate(move, 30);
        BeginAnimation(property, move);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double x = (double)GetValue(SightXProperty), y = (double)GetValue(SightYProperty), lid = (double)GetValue(LidProperty);
        var white = (Brush)FindResource("Fg");
        for (int side = -1; side <= 1; side += 2)
        {
            var center = new Point(ActualWidth / 2 + side * 8.5, ActualHeight / 2);
            dc.DrawEllipse(white, null, center, 5.4, Math.Max(0.7, 6.6 * lid));
            if (lid > 0.4) dc.DrawEllipse((Brush)FindResource("Surface"), null, new Point(center.X + x * 2.3, center.Y + y * 2.8), 2.7, 2.7 * lid);
        }
    }

    private static DependencyProperty Animated(string name, double initial) =>
        DependencyProperty.Register(name, typeof(double), typeof(IdleEyes), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));
}
