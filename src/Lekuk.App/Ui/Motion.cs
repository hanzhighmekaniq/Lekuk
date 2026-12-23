using System.Windows;
using System.Windows.Media.Animation;

namespace Lekuk.App.Ui;

/// <summary>Satu pintu untuk lama dan FPS animasi, supaya pilihan pengguna dan penghemat baterai berlaku di semua jendela.</summary>
public static class Motion
{
    private static AppServices? _app;

    public static void Follow(AppServices app) => _app = app;

    /// <summary>Animasi dimatikan di Pengaturan Windows bila ini salah.</summary>
    public static bool IsOn => SystemParameters.ClientAreaAnimation;

    /// <summary>Lama gerakan menurut pengaturan.</summary>
    public static TimeSpan Time(double milliseconds) =>
        IsOn ? TimeSpan.FromMilliseconds(milliseconds * (_app?.Settings.Current.FastAnimation == true ? 0.55 : 1)) : TimeSpan.Zero;

    public static void Play(this IAnimatable target, DependencyProperty property, AnimationTimeline move)
    {
        Timeline.SetDesiredFrameRate(move, _app?.AnimationFps() ?? 60);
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
