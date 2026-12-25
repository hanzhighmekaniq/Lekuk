using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Media;

namespace Lekuk.App.Pages;

public partial class MusicPage : PageView
{
    // Cukup halus untuk bilah posisi dan pergantian lirik, dan hanya berjalan saat halaman terlihat.
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private bool _dragging, _updating;
    private Lyrics? _words, _shownOf;
    private int _shown = -2;
    private bool _synced;
    private readonly TranslateTransform _rise = new();

    public MusicPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Previous.Click += (_, _) => _ = App.Media.Previous();
        Play.Click += (_, _) => _ = App.Media.PlayPause();
        Next.Click += (_, _) => _ = App.Media.Next();
        Retry.Click += (_, _) => App.Media.Retry();
        Earlier.Click += (_, _) => App.Settings.Update(s => s.LyricsOffsetMs -= 100);
        Later.Click += (_, _) => App.Settings.Update(s => s.LyricsOffsetMs += 100);
        Floating.WhenToggled(on => App.Settings.Update(s => s.FloatingLyrics = on));
        OpenPlayer.Click += (_, _) => Shell.Open(App.Settings.Current.MusicWebUrl);

        Seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => _dragging = true));
        Seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { _dragging = false; Jump(); }));
        Seek.ValueChanged += (_, _) => { if (!_updating && !_dragging) Jump(); };

        Lines.RenderTransform = _rise;
        // Baris yang tidak muat memudar di bawah, bukan terpotong di tengah huruf.
        Stage.SizeChanged += (_, e) => Stage.OpacityMask = new LinearGradientBrush([new(Colors.Black, 0), new(Colors.Black, 0.72), new(Colors.Transparent, 1)], new Point(0, 0), new Point(0, Math.Max(1, e.NewSize.Height))) { MappingMode = BrushMappingMode.Absolute };
        _clock.Tick += (_, _) => ShowPosition();
        App.Media.Changed += RefreshIfShown;
        App.Settings.Changed += RefreshIfShown;
    }

    public override Size PageSize => App.Media.Current is null ? new(560, 208) : new(560, _words is not null ? 360 : _synced ? 324 : 270);

    protected override void OnShown() => UpdateClock();
    protected override void OnHidden() { _clock.Stop(); Cassette.Spin(false); }

    private void RefreshIfShown() { if (IsShown) Refresh(); }

    public override void Refresh()
    {
        var media = App.Media.Current;
        var settings = App.Settings.Current;
        bool changed = (media is null) != (Empty.Visibility == Visibility.Visible);
        Player.Visibility = media is null ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = media is null ? Visibility.Visible : Visibility.Collapsed;
        OpenPlayer.Visibility = settings.MusicWebUrl.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Tanpa penanda waktu, baris yang sedang dinyanyikan tidak diketahui; seluruh liriknya ditampilkan untuk digulir.
        var words = App.Media.Lyrics is { IsSynced: false } plain ? plain : null;
        if (words != _words)
        {
            _words = words;
            AllWords.Text = words is null ? "" : string.Join('\n', words.Lines.Select(l => l.Text)).Trim();
            Words.ScrollToTop();
            changed = true;
        }
        bool synced = App.Media.Lyrics is { IsSynced: true };
        if (synced != _synced) (_synced, changed) = (synced, true);
        Words.Show(words is not null);
        Stage.Show(synced);
        Singing.Show(words is null && !synced);
        Tint(settings);
        if (changed) RequestResize();
        UpdateClock();
        if (media is null) return;

        bool cassette = settings.MusicStyle == MusicStyle.Cassette;
        CoverBox.Visibility = cassette ? Visibility.Collapsed : Visibility.Visible;
        Cassette.Visibility = cassette ? Visibility.Visible : Visibility.Collapsed;
        Cassette.Label = media.Title;
        Cover.ImageSource = App.Media.Cover;
        Track.Text = media.Title;
        Artist.Text = media.Artist;
        Source.Text = MediaInfo.AppName(media.AppId);
        ShowPlayState(Play, media.IsPlaying);
        Previous.IsEnabled = media.CanPrevious;
        Next.IsEnabled = media.CanNext;
        Seek.IsEnabled = media.CanSeek;
        Seek.Maximum = Math.Max(1, media.Duration.TotalSeconds);
        Total.Text = media.Duration > TimeSpan.Zero ? Format(media.Duration) : "";
        Floating.IsChecked = settings.FloatingLyrics;
        Floating.SetResourceReference(ForegroundProperty, settings.FloatingLyrics ? "Accent" : "Fg");
        Offset.Text = settings.LyricsOffsetMs == 0 ? T("Lirik pas") : $"{L.Fixed((settings.LyricsOffsetMs / 1000.0).ToString("+0.0;-0.0", Culture))} {T("dtk")}";
        OffsetPanel.Visibility = App.Media.Lyrics is { IsSynced: true } ? Visibility.Visible : Visibility.Collapsed;
        ShowPosition();
    }

    public static void ShowPlayState(Button button, bool playing)
    {
        button.Content = playing ? "\uE769" : "\uE768";
        button.ToolTip = playing ? T("Jeda") : T("Putar");
        AutomationProperties.SetName(button, playing ? T("Jeda") : T("Putar"));
    }

    private void UpdateClock()
    {
        bool run = IsShown && App.Media.Current is { IsPlaying: true };
        if (run != _clock.IsEnabled) { if (run) _clock.Start(); else _clock.Stop(); }
        Cassette.Spin(run && App.Settings.Current.MusicStyle == MusicStyle.Cassette);
    }

    private void ShowPosition()
    {
        if (App.Media.Current is not { } media) return;
        var position = _dragging ? TimeSpan.FromSeconds(Seek.Value) : media.PositionNow(DateTimeOffset.Now);
        Elapsed.Text = Format(position);
        if (!_dragging)
        {
            _updating = true;
            Seek.Value = position.TotalSeconds;
            _updating = false;
        }

        Retry.Visibility = App.Media.LyricsState == LyricsState.Offline ? Visibility.Visible : Visibility.Collapsed;
        var lyrics = App.Media.Lyrics;
        if (lyrics is { IsSynced: true })
        {
            ShowLines(lyrics, media);
            return;
        }
        LineMessage.Text = App.Media.LyricsState switch
        {
            LyricsState.Loading => T("Mencari lirik…"),
            LyricsState.NotFound => T("Lirik belum ditemukan untuk lagu ini."),
            LyricsState.Instrumental => T("Lagu instrumental."),
            LyricsState.Offline => T("Lirik tidak bisa diambil. Periksa koneksi internet."),
            LyricsState.Disabled or LyricsState.NotSong => media.Album,
            _ => "",
        };
    }

    private void ShowLines(Lyrics lyrics, MediaInfo media)
    {
        var position = App.Media.LyricPosition;
        int index = lyrics.IndexAt(position);
        if (index != _shown || lyrics != _shownOf)
        {
            // Baris berikutnya naik dari tempatnya sendiri, jadi mata tidak kehilangan jejaknya.
            double climb = lyrics == _shownOf && index == _shown + 1 && IsShown ? LineNow.ActualHeight + LineNext.Margin.Top : 0;
            (_shown, _shownOf) = (index, lyrics);
            LineNow.Text = Line(index);
            LineNext.Text = index + 1 < lyrics.Lines.Count ? Line(index + 1) : "";
            LineAfter.Text = index + 2 < lyrics.Lines.Count ? Line(index + 2) : "";
            LineNext.Wait();
            LineAfter.Wait();
            _rise.Play(TranslateTransform.YProperty, 0, climb > 0 ? 380 : 0, new CubicEase { EasingMode = EasingMode.EaseOut }, from: climb);
        }
        // Tanpa gaya karaoke, baris yang sedang dinyanyikan langsung menyala penuh.
        if (index < 0) { LineNow.Sing(TimeSpan.Zero, TimeSpan.Zero, 0); return; }
        var sung = App.Settings.Current.LyricsGlow ? lyrics.SungFor(index) : TimeSpan.Zero;
        LineNow.Sing(position - lyrics.Lines[index].Time, sung, media.IsPlaying ? media.Rate : 0);

        string Line(int at) => at >= 0 && lyrics.Lines[at].Text.Length > 0 ? lyrics.Lines[at].Text : "♪";
    }

    /// <summary>Teks redup disesuaikan supaya tetap terbaca di atas warna sampul.</summary>
    private void Tint(AppSettings settings)
    {
        var tone = settings.LyricsGlow && App.Media is { Current: not null, CoverTone: { } cover } ? Theme.Tone.Tinted(cover) : null;
        if (tone == _tone) return;
        _tone = tone;
        foreach (var (key, color) in new[] { ("FgDim", tone?.TextDim), ("FgFaint", tone?.TextFaint), ("AccentText", tone?.AccentText) })
        {
            Resources.Remove(key);
            if (color is { } c) Resources[key] = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        }
    }

    private SurfaceTone? _tone;

    private void Jump() => _ = App.Media.Seek(TimeSpan.FromSeconds(Seek.Value));

    private static string Format(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
}
