using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Isi notch saat tertutup: tiga slot, dengan kegiatan yang sedang berlangsung di tengah.</summary>
public partial class IdleBar : UserControl
{
    private const double MinWidthClosed = 204, ThinWidth = 116, LyricWidth = 240, LyricLeast = 150;
    /// <summary>Batas lebar selama lirik tampil, yang juga disisakan bar atas; hanya terlewati bila slot sampingnya sangat penuh.</summary>
    public const double LyricMost = 480;
    private static readonly TimeSpan FinishedVisible = TimeSpan.FromSeconds(10);

    private sealed record Activity(string Text, Brush? Dot = null, ImageSource? Picture = null, string? Glyph = null, bool Sings = false);

    private string _measured = "";
    private double _width = MinWidthClosed;
    private readonly DispatcherTimer _nextLine = new();
    private readonly TranslateTransform _roll = new();
    private AppServices? _app;
    private string _line = "";

    public IdleBar()
    {
        InitializeComponent();
        Lyric.RenderTransform = _roll;
        _nextLine.Tick += (_, _) => Sing();
        Unloaded += (_, _) => _nextLine.Stop();
    }

    public bool IsGreeting => Hello.Visibility == Visibility.Visible;

    /// <summary>Lirik lagu sedang menempati bagian tengahnya.</summary>
    public bool Sings => LyricBox.Visibility == Visibility.Visible && CenterPart.Visibility == Visibility.Visible;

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
        _app = app;
        _nextLine.Stop();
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
        if (new[] { s.LeftSlot, s.CenterSlot, s.RightSlot }.Any(slot => slot is IdleSlot.Temperature or IdleSlot.Gpu or IdleSlot.GpuTemperature)) app.Stats.WantSensors();
        var system = app.Stats.Snapshot with { Tasks = app.Tasks.LeftToday, Water = (int)(app.Water.Progress * 100) };

        Write(Left, s.LeftSlot, IdleText.Format(s.LeftSlot, now, system), power);
        string chosen = full ? IdleText.Format(s.CenterSlot, now, system) : "";
        if (full && activity is null) Write(Center, s.CenterSlot, chosen, power);
        else Write(Center, IdleSlot.Empty, activity?.Text ?? L.Clock(now), power);
        bool sings = activity is { Sings: true };
        Show(Center, Center.Text.Length > 0 && !sings);
        Show(LyricBox, sings);
        // Kegiatan seperti status AI bisa berlangsung berjam-jam, jadi isi pilihan pengguna tampil di sebelahnya.
        bool beside = activity is not null && chosen.Length > 0;
        Write(Extra, beside ? s.CenterSlot : IdleSlot.Empty, beside ? chosen : "", power);
        Show(Extra, beside);
        Show(Logo, !full && s.ThinLogo);
        (Logo.Width, Logo.Margin) = (15, new Thickness(0, 0, 8, 0));
        // Matanya menempati bagian tengah selama tidak ada yang perlu ditampilkan di sana.
        // Selama kata sandi diketik, matanya tampil terpejam walau ada kegiatan lain.
        bool shy = s.IdleEyes && full && app.Passwords.IsTyping, eyes = s.IdleEyes && full && (Center.Text.Length == 0 || shy);
        if (shy)
        {
            (activity, sings) = (null, false);
            (Center.Text, Center.Tag) = ("", null); // tanpa tandanya, isinya ditulis lagi sesudahnya
            foreach (UIElement part in new UIElement[] { Center, LyricBox, Extra }) Show(part, false);
        }
        (Eyes.Shape, Eyes.Follows, Eyes.IsShut) = (s.EyeStyle, s.EyesFollow, shy);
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
        int missed = app.Alerts.Missed;
        Show(Missed, missed > 0);
        MissedText.Text = missed > 9 ? "9+" : missed.ToString(L.Culture);

        double? ring = s.Ring switch
        {
            StatusRing.Battery => power.Percent / 100.0,
            StatusRing.Water => app.Water.Progress,
            StatusRing.Tasks => app.Tasks.Book.Progress,
            _ => null,
        };
        bool low = s.Ring == StatusRing.Battery && IsLow(power);
        Show(Ring, ring is not null);
        Show(RingBolt, ring is not null && s.Ring == StatusRing.Battery && power.PluggedIn);
        Ring.Set(ring ?? 0, low ? Theme.Red : Theme.Accent, Theme.Track);
        Show(RingText, ring is not null && s.RingPercent);
        RingText.Text = $"{Math.Round((ring ?? 0) * 100)}%";

        // Mengukur ulang hanya bila isinya berubah.
        string signature = $"{look}|{eyes}{s.EyeStyle}{shy}|{Logo.Visibility}|{Left.Text}|{Center.Text}|{Extra.Text}|{Right.Text}|{activity?.Glyph}|{activity?.Dot is null}|{activity?.Picture is null}|{sings}|{Ring.Visibility}{(s.RingPercent ? RingText.Text : "")}|{power.PluggedIn}|{missed}";
        if (signature == _measured)
        {
            if (sings && !open) Sing();
            return _width;
        }
        _measured = signature;
        LyricBox.Width = LyricWidth;
        if (!full) return _width = Math.Ceiling(Math.Max(84, Need(CenterPart)));
        double side = Math.Max(Need(LeftPart), Need(RightPart));
        double middle = Need(CenterPart), over = sings ? Math.Clamp(2 * side + middle - LyricMost, 0, LyricWidth - LyricLeast) : 0;
        if (over > 0) LyricBox.Width = Math.Floor(LyricWidth - over);
        _width = Math.Ceiling(Math.Max(MinWidthClosed, 2 * side + middle - over + (CenterPart.Visibility == Visibility.Visible ? 0 : 24)));
        _line = "";
        if (sings && !open) Sing();
        return _width;
    }

    /// <summary>Menampilkan baris yang sedang dinyanyikan, lalu bangun lagi tepat saat baris berikutnya.</summary>
    private void Sing()
    {
        _nextLine.Stop();
        if (_app?.Media is not { Current: { IsPlaying: true } media, Lyrics: { } lyrics }) return;
        var position = _app.Media.LyricPosition;
        int index = lyrics.PreviewIndex(position, media.Duration);
        var wait = lyrics.UntilNext(position);
        if (wait is { } soon)
        {
            _nextLine.Interval = TimeSpan.FromMilliseconds(Math.Clamp(soon.TotalMilliseconds / Math.Max(0.1, media.Rate) + 5, 15, 10_000));
            _nextLine.Start();
        }
        // Sebelum baris pertama, judulnya memperkenalkan lagunya.
        string text = index < 0 ? media.Title : lyrics.Lines[index].Text is { Length: > 0 } words ? words : "♪";
        if (!lyrics.IsSynced) text = "≈ " + text;
        string line = $"{media.AppId}|{media.TrackKey}|{index}|{text}";
        bool glow = _app.Settings.Current.LyricsGlow;
        var sung = glow && index >= 0 ? lyrics.SungFor(index) : TimeSpan.Zero;
        var at = index < 0 ? TimeSpan.Zero : position - lyrics.Lines[index].Time;
        if (line == _line) { Lyric.Sing(at, sung, media.Rate); return; }
        _line = line;
        Lyric.Text = text;
        Lyric.Sing(at, sung, media.Rate);
        Lyric.MaxWidth = double.PositiveInfinity;
        double room = LyricBox.Width, over = Need(Lyric) - room;
        Canvas.SetLeft(Lyric, Math.Max(0, -over / 2));
        Lyric.Play(OpacityProperty, 1, 180, from: 0);
        _roll.Play(TranslateTransform.YProperty, 0, 220, new CubicEase(), from: 7);
        _roll.BeginAnimation(TranslateTransform.XProperty, null);
        // Baris yang tidak muat berjalan ke samping sampai ujungnya terbaca sebelum baris berikutnya.
        Lyric.MaxWidth = over > 0 && !Motion.IsOn ? room : double.PositiveInfinity;
        if (over <= 0 || !Motion.IsOn) return;
        double span = Math.Clamp(wait?.TotalMilliseconds ?? 5000, 900, 9000);
        // Yang sedang menyala tetap di sekitar tengah kotaknya.
        double left = (sung - at).TotalMilliseconds / Math.Max(0.1, media.Rate), reach = room * 0.55 / (room + over), end = room * 0.8 / (room + over);
        var (start, length) = sung > TimeSpan.Zero && left > 900 ? (left * reach, left * Math.Max(0.2, 1 - reach - (1 - end) * 0.3)) : (span * 0.2, span * 0.55);
        _roll.Play(TranslateTransform.XProperty, new DoubleAnimation(0, -over - 2, TimeSpan.FromMilliseconds(length)) { BeginTime = TimeSpan.FromMilliseconds(start) }, 30);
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
        if (!urgent && s.ShowMusicInBar && s.LyricsInBar && app.Media.Lyrics is not null && app.Media.Current is { IsPlaying: true } playing)
            return new(playing.Title, session is null ? null : AiPage.StateColor(session.State), app.Media.Cover, app.Media.Cover is null ? "\uE8D6" : null, true);
        if (!urgent && app.Updates.Percent is { } percent) return new(T("Mengunduh {0}%", percent), Glyph: "\uE896");
        if (!urgent && s.ShowTimerInBar && app.Timers.RunningText(now) is { } time) return new(time, Glyph: "\uE916");
        if (!urgent && s.PrayerInBar && app.Prayer.IsReady && app.Prayer.Next(now) is { } prayer && prayer.At - now < TimeSpan.FromMinutes(15))
            return new($"{prayer.Name} {PrayerService.Left(prayer.At - now)}", Glyph: "\uE823");
        // Selama lagu diputar, status AI yang tidak mendesak cukup berupa titik di sebelahnya.
        if (!urgent && s.ShowMusicInBar && app.Media.Current is { IsPlaying: true } media)
            return new(media.Title, session is null ? null : AiPage.StateColor(session.State), app.Media.Cover, app.Media.Cover is null ? "\uE8D6" : null);
        return session is null ? null : new(AiText.Short(session, now), Dot: AiPage.StateColor(session.State));
    }

    private static double Need(UIElement part)
    {
        part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return part.DesiredSize.Width;
    }

    private static void Show(UIElement element, bool visible) =>
        element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
}
