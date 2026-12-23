using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Isi notch saat tertutup: tiga slot, dengan kegiatan yang sedang berlangsung di tengah.</summary>
public partial class IdleBar : UserControl
{
    private const double MinWidthClosed = 204, ThinWidth = 116;
    private static readonly TimeSpan FinishedVisible = TimeSpan.FromSeconds(10);

    private sealed record Activity(string Text, Brush? Dot = null, ImageSource? Picture = null, string? Glyph = null);

    private string _measured = "";
    private double _width = MinWidthClosed;

    public IdleBar() => InitializeComponent();

    public bool IsGreeting => Hello.Visibility == Visibility.Visible;

    /// <summary>Sapaan yang menggantikan semua isi untuk sesaat; null mengembalikannya.</summary>
    public string? Greeting
    {
        set
        {
            Show(Hello, value is not null);
            Hello.Text = value ?? "";
            if (value is null || !Motion.IsOn) return;
            // Terbuka dari kiri, seperti sedang ditulis.
            Hello.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var clip = new RectangleGeometry(new Rect(0, 0, 0, 60));
            Hello.Clip = clip;
            clip.Play(RectangleGeometry.RectProperty, new RectAnimation(new Rect(0, 0, Hello.DesiredSize.Width + 4, 60), TimeSpan.FromMilliseconds(900)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        }
    }

    /// <param name="open">Notch sedang terbuka, jadi bilah ini tidak terlihat.</param>
    /// <returns>Lebar yang dibutuhkan isinya.</returns>
    public double Update(AppServices app, ClosedLook look = ClosedLook.Full, bool open = false)
    {
        var s = app.Settings.Current;
        bool full = look == ClosedLook.Full && !IsGreeting;
        Show(LeftPart, full);
        Show(RightPart, full);
        if (IsGreeting || look == ClosedLook.Thin)
        {
            Eyes.IsOn = false;
            foreach (UIElement part in CenterPart.Children) Show(part, part == Logo && s.ThinLogo && !IsGreeting);
            Logo.Width = 13;
            Logo.Margin = default;
            Show(CenterPart, !IsGreeting);
            _measured = "";
            return _width = IsGreeting ? Math.Max(MinWidthClosed, Need(Hello) + 60) : ThinWidth;
        }
        var now = DateTime.Now;
        var power = app.Stats.Power;
        var activity = full ? FindActivity(app) : null;
        var system = app.Stats.Snapshot with { Tasks = app.Tasks.LeftToday, Water = (int)(app.Water.Progress * 100) };

        Write(Left, s.LeftSlot, IdleText.Format(s.LeftSlot, now, system), power);
        if (full && activity is null) Write(Center, s.CenterSlot, IdleText.Format(s.CenterSlot, now, system), power);
        else Write(Center, IdleSlot.Empty, activity?.Text ?? L.Clock(now), power);
        Show(Center, Center.Text.Length > 0);
        Show(Logo, !full && s.ThinLogo);
        (Logo.Width, Logo.Margin) = (15, new Thickness(0, 0, 8, 0));
        // Matanya menempati bagian tengah selama tidak ada yang perlu ditampilkan di sana.
        bool eyes = s.IdleEyes && full && Center.Text.Length == 0;
        Eyes.IsOn = eyes && !open;
        Show(Eyes, eyes);
        Write(Right, s.RightSlot, IdleText.Format(s.RightSlot, now, system), power);

        Show(Dot, activity?.Dot is not null);
        Dot.Fill = activity?.Dot;
        Show(Picture, activity?.Picture is not null);
        PictureBrush.ImageSource = activity?.Picture;
        Show(Glyph, activity?.Glyph is not null);
        Glyph.Text = activity?.Glyph ?? "";
        Show(CenterPart, Center.Text.Length > 0 || eyes);

        double? ring = s.Ring switch
        {
            StatusRing.Battery => power.Percent / 100.0,
            StatusRing.Water => app.Water.Progress,
            StatusRing.Tasks => app.Tasks.Progress,
            _ => null,
        };
        bool low = s.Ring == StatusRing.Battery && IsLow(power);
        Show(Ring, ring is not null);
        Show(RingBolt, ring is not null && s.Ring == StatusRing.Battery && power.PluggedIn);
        Ring.Set(ring ?? 0, low ? Theme.Red : Theme.Accent, Theme.Track);
        Show(RingText, ring is not null && s.RingPercent);
        RingText.Text = $"{Math.Round((ring ?? 0) * 100)}%";

        // Mengukur ulang hanya bila isinya berubah.
        string signature = $"{look}|{eyes}|{Logo.Visibility}|{Left.Text}|{Center.Text}|{Right.Text}|{activity?.Glyph}|{activity?.Dot is null}|{activity?.Picture is null}|{Ring.Visibility}{(s.RingPercent ? RingText.Text : "")}|{power.PluggedIn}";
        if (signature == _measured) return _width;
        _measured = signature;
        if (!full) return _width = Math.Ceiling(Math.Max(84, Need(CenterPart)));
        double side = Math.Max(Need(LeftPart), Need(RightPart));
        _width = Math.Ceiling(Math.Max(MinWidthClosed, 2 * side + Need(CenterPart) + (CenterPart.Visibility == Visibility.Visible ? 0 : 24)));
        return _width;
    }

    private static bool IsLow(PowerState power) => power is { Percent: <= 20, PluggedIn: false };

    /// <summary>Baterai diberi petir saat adaptor terpasang, dan merah saat hampir habis.</summary>
    private static void Write(TextBlock block, IdleSlot slot, string text, PowerState power)
    {
        bool battery = slot == IdleSlot.Battery && power.Percent is not null, bolt = battery && power.PluggedIn, low = battery && IsLow(power);
        string content = $"{text}|{bolt}|{low}|{Theme.Accent}";
        if (block.Tag as string == content) return;
        (block.Tag, block.Text) = (content, text);
        if (low) block.Foreground = Theme.Red; else block.ClearValue(TextBlock.ForegroundProperty);
        if (!bolt) return;
        var mark = new Run("\uE945 ") { FontSize = 11 };
        mark.SetResourceReference(TextElement.FontFamilyProperty, "Icons");
        mark.SetResourceReference(TextElement.ForegroundProperty, "AccentText");
        block.Inlines.InsertBefore(block.Inlines.FirstInline, mark);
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
