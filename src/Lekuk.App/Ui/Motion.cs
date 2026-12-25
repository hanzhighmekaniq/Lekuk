using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lekuk.App.Ui;

/// <summary>Satu pintu untuk lama dan FPS animasi, supaya pilihan pengguna dan penghemat baterai berlaku di semua jendela.</summary>
public static class Motion
{
    private static AppServices? _app;

    public static void Follow(AppServices app) => _app = app;

    /// <summary>Animasi dimatikan di Pengaturan Windows bila ini salah.</summary>
    public static bool IsOn => SystemParameters.ClientAreaAnimation;

    // Satu pantulan kecil saat dilepas. Jam animasi WPF berhenti setelah kembali ke sasaran.
    public static readonly IEasingFunction Spring = new SpringEase();

    private sealed class SpringEase : IEasingFunction
    {
        public double Ease(double t)
        {
            if (t >= 1) return 1;
            return 1 - Math.Exp(-7 * t) * (Math.Cos(10 * t) + 0.7 * Math.Sin(10 * t));
        }
    }

    public static void Press(ScaleTransform scale, double x, double y)
    {
        if (!IsOn) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        scale.Play(ScaleTransform.ScaleXProperty, x, 105, ease);
        scale.Play(ScaleTransform.ScaleYProperty, y, 105, ease);
    }

    public static void Release(ScaleTransform scale)
    {
        scale.Play(ScaleTransform.ScaleXProperty, 1, 315, Spring);
        scale.Play(ScaleTransform.ScaleYProperty, 1, 315, Spring);
    }

    /// <summary>Lama gerakan menurut pengaturan.</summary>
    public static TimeSpan Time(double milliseconds) =>
        IsOn ? TimeSpan.FromMilliseconds(milliseconds * (_app?.Settings.Current.FastAnimation == true ? 0.55 : 1)) : TimeSpan.Zero;

    /// <param name="most">Batas FPS untuk gerak yang lama dan pelan.</param>
    public static void Play(this IAnimatable target, DependencyProperty property, AnimationTimeline move, int most = int.MaxValue)
    {
        Timeline.SetDesiredFrameRate(move, Math.Min(most, _app?.AnimationFps() ?? 60));
        target.BeginAnimation(property, move);
    }

    /// <summary>Bergerak dari nilainya sekarang, jadi arahnya bisa berbalik di tengah jalan tanpa lompatan.</summary>
    public static void Play(this IAnimatable target, DependencyProperty property, double to, double milliseconds, IEasingFunction? easing = null, double? from = null, Action? done = null)
    {
        var move = new DoubleAnimation { From = from, To = to, Duration = Time(milliseconds), EasingFunction = easing };
        if (done is not null) move.Completed += (_, _) => done();
        target.Play(property, move);
    }
}
