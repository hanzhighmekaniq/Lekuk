using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;

namespace Lekuk.App;

/// <summary>Isi notch saat tertutup: tiga slot, dengan kegiatan yang sedang berlangsung di tengah.</summary>
public partial class IdleBar : UserControl
{
    private const double MinWidthClosed = 204;
    private static readonly TimeSpan FinishedVisible = TimeSpan.FromSeconds(10);

    private sealed record Activity(string Text, Brush? Dot = null, ImageSource? Picture = null, string? Glyph = null);

    private string _measured = "";
    private double _width = MinWidthClosed;

    public IdleBar() => InitializeComponent();

    /// <returns>Lebar yang dibutuhkan isinya.</returns>
    public double Update(AppServices app)
    {
        var s = app.Settings.Current;
        var now = DateTime.Now;
        var power = app.Stats.Power;
        var activity = FindActivity(app);
        var system = app.Stats.Snapshot with { Tasks = app.Tasks.LeftToday, Water = (int)(app.Water.Progress * 100) };

        Left.Text = IdleText.Format(s.LeftSlot, now, system);
        Center.Text = activity?.Text ?? IdleText.Format(s.CenterSlot, now, system);
        Right.Text = IdleText.Format(s.RightSlot, now, system);

        Show(Dot, activity?.Dot is not null);
        Dot.Fill = activity?.Dot;
        Show(Picture, activity?.Picture is not null);
        PictureBrush.ImageSource = activity?.Picture;
        Show(Glyph, activity?.Glyph is not null);
        Glyph.Text = activity?.Glyph ?? "";
        Show(CenterPart, Center.Text.Length > 0);

        Show(Bolt, power is { Percent: not null, PluggedIn: true } && s.RightSlot == IdleSlot.Battery);
        double? ring = s.Ring switch
        {
            StatusRing.Battery => power.Percent / 100.0,
            StatusRing.Water => app.Water.Progress,
            StatusRing.Tasks => app.Tasks.Progress,
            _ => null,
        };
        bool low = s.Ring == StatusRing.Battery && power is { Percent: <= 20, PluggedIn: false };
        Show(Ring, ring is not null);
        Ring.Set(ring ?? 0, low ? Theme.Red : Theme.Accent, Theme.Track);
        Show(RingText, ring is not null && s.RingPercent);
        RingText.Text = $"{Math.Round((ring ?? 0) * 100)}%";

        // Mengukur ulang hanya bila isinya berubah.
        string signature = $"{Left.Text}|{Center.Text}|{Right.Text}|{activity?.Glyph}|{activity?.Dot is null}|{activity?.Picture is null}|{Ring.Visibility}{(s.RingPercent ? RingText.Text : "")}|{Bolt.Visibility}";
        if (signature == _measured) return _width;
        _measured = signature;
        double side = Math.Max(Need(LeftPart), Need(RightPart));
        _width = Math.Ceiling(Math.Max(MinWidthClosed, 2 * side + Need(CenterPart) + (Center.Text.Length > 0 ? 0 : 24)));
        return _width;
    }

    private static Activity? FindActivity(AppServices app)
    {
        var s = app.Settings.Current;
        var now = DateTimeOffset.Now;
        var session = s.ShowAiInBar ? app.Ai.Sessions.Ordered().FirstOrDefault(x => x.NeedsAttention || x.State == AiState.Working
            || (x.State is AiState.Done or AiState.Failed && now - x.StateSince < FinishedVisible)) : null;
        bool urgent = session is { NeedsAttention: true };
        if (!urgent && s.ShowTimerInBar && app.Timers.RunningText(now) is { } time) return new(time, Glyph: "\uE916");
        if (!urgent && s.PrayerInBar && app.Prayer.IsReady && app.Prayer.Next(now) is { } prayer && prayer.At - now < TimeSpan.FromMinutes(15))
            return new($"{prayer.Name} {PrayerService.Left(prayer.At - now)}", Glyph: "\uE823");
        if (session is not null) return new(AiText.Short(session, now), Dot: AiPage.StateColor(session.State));

        if (s.ShowMusicInBar && app.Media.Current is { IsPlaying: true } media)
            return new(media.Title, Picture: app.Media.Cover, Glyph: app.Media.Cover is null ? "\uE8D6" : null);
        return null;
    }

    private static double Need(UIElement part)
    {
        part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return part.DesiredSize.Width;
    }

    private static void Show(UIElement element, bool visible) =>
        element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
}
