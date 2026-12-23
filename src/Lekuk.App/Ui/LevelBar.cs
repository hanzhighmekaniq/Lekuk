using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lekuk.App.Ui;

/// <summary>Bilah tebal untuk volume dan kecerahan.</summary>
public sealed class LevelBar : FrameworkElement
{
    private static readonly DependencyProperty LevelProperty = DependencyProperty.Register("Level", typeof(double), typeof(LevelBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private Brush _fill = Theme.Accent;

    /// <param name="fps">0 untuk langsung ke nilai akhirnya.</param>
    public void Set(double level, Brush fill, int fps)
    {
        _fill = fill;
        var animation = new DoubleAnimation(level, TimeSpan.FromMilliseconds(fps > 0 && SystemParameters.ClientAreaAnimation ? 120 : 0)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        if (fps > 0) Timeline.SetDesiredFrameRate(animation, fps);
        BeginAnimation(LevelProperty, animation);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double h = ActualHeight, r = h / 2, width = Math.Clamp((double)GetValue(LevelProperty), 0, 1) * ActualWidth;
        dc.DrawRoundedRectangle(Theme.Track, null, new Rect(0, 0, ActualWidth, h), r, r);
        if (width > 0.5) dc.DrawRoundedRectangle(_fill, null, new Rect(0, 0, Math.Max(h, width), h), r, r);
    }
}
