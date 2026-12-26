using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Desk;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Lirik di atas desktop yang bisa digeser: hanya hurufnya, atau di atas kaca sampul lagu. Bangun hanya saat baris berganti.</summary>
public partial class FloatingLyrics : Window
{
    private const double HeaderTall = 60, Edge = 28;
    /// <summary>Tetap tampil sebentar setelah dijeda, supaya tombol putarnya masih bisa ditekan.</summary>
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(20);
    private static readonly Brush Catch = Frozen(Color.FromArgb(1, 0, 0, 0)), Pill = Frozen(Color.FromArgb(0xB8, 0x10, 0x11, 0x16)), White = Frozen(Colors.White),
        DarkRim = Frozen(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));

    private readonly AppServices _app;
    private readonly DispatcherTimer _next = new();
    private readonly Button _play, _lock;
    private ImageSource? _glassOf;
    private ImageBrush? _glass;
    private bool _wanted, _headed = true;
    private DateTime _pausedAt = DateTime.MinValue;
    private string _dressed = "";

    public FloatingLyrics(AppServices app)
    {
        _app = app;
        InitializeComponent();
        Controls.Children.Add(Make.IconButton("\uE892", T("Lagu sebelumnya"), () => _ = _app.Media.Previous(), true));
        Controls.Children.Add(_play = Make.IconButton("\uE768", T("Putar"), () => _ = _app.Media.PlayPause(), true));
        Controls.Children.Add(Make.IconButton("\uE893", T("Lagu berikutnya"), () => _ = _app.Media.Next(), true));
        Controls.Children.Add(new Border { Width = 8 });
        Controls.Children.Add(Make.IconButton("\uE790", T("Ganti latar lirik"), () => _app.Settings.Update(s => s.LyricsBack = (LyricsBack)(((int)s.LyricsBack + 1) % 3)), true));
        Controls.Children.Add(_lock = Make.IconButton("\uE72E", T("Kunci. Buka lagi dengan klik kanan ikon HanzDeck di dekat jam."), () => _app.Settings.Update(s => s.FloatingLyricsLocked = true), true));
        Controls.Children.Add(Make.IconButton("\uE8BB", T("Tutup lirik melayang"), () => _app.Settings.Update(s => s.FloatingLyrics = false), true));
        foreach (var button in Controls.Children.OfType<Button>()) (button.Focusable, button.Width) = (false, 30);
        _play.FontSize = 14;

        _next.Tick += (_, _) => Update();
        _app.Media.Changed += Update;
        _app.Settings.Changed += Update;
        _app.ThemeChanged += Update;
        _app.FullscreenChanged += Update;
        MouseEnter += (_, _) => ShowHeader();
        MouseLeave += (_, _) => { ShowHeader(); Update(); };
        MouseLeftButtonDown += (_, _) =>
        {
            DragMove();
            _app.Settings.Update(s => (s.FloatingLyricsX, s.FloatingLyricsY) = (Left, Top));
        };
        SourceInitialized += (_, _) => { OverlayWindow.MakeOverlay(Handle); Guard.Keep(this); };
        Closed += (_, _) => Leave();
    }

    /// <summary>Digambar di luar layar, untuk pemeriksa tampilan.</summary>
    internal bool IsOffscreen { get; init; }
    internal bool Pointed { get; set; }

    private nint Handle => new WindowInteropHelper(this).Handle;

    private void Leave()
    {
        _next.Stop();
        _app.Media.Changed -= Update;
        _app.Settings.Changed -= Update;
        _app.ThemeChanged -= Update;
        _app.FullscreenChanged -= Update;
    }

    public void Update()
    {
        _next.Stop();
        var s = _app.Settings.Current;
        var media = _app.Media.Current;
        if (media is { IsPlaying: true } or null) _pausedAt = DateTime.MinValue;
        else if (_pausedAt == DateTime.MinValue) _pausedAt = DateTime.Now;
        bool lingers = media is { IsPlaying: false } && IsVisible && (IsMouseOver || DateTime.Now - _pausedAt < Linger);
        if (!s.FloatingLyrics || _app.IsFullscreen || _app.Media.Lyrics is not { IsSynced: true } lyrics || media is null || !media.IsPlaying && !lingers)
        {
            Reveal(false);
            return;
        }

        Dress(s);
        Track.Text = media.Title;
        Artist.Text = media.Artist;
        Cover.ImageSource = _app.Media.Cover;
        MusicPage.ShowPlayState(_play, media.IsPlaying);
        if (!IsVisible)
        {
            Place(s.FloatingLyricsX, s.FloatingLyricsY);
            Show();
            UpdateLayout();
        }
        Reveal(true);
        OverlayWindow.SetClickThrough(Handle, s.FloatingLyricsLocked);

        var position = _app.Media.LyricPosition;
        Words.Show(lyrics, lyrics.IndexAt(position), position, media.IsPlaying ? media.Rate : 0, s.LyricsGlow);
        var wait = !media.IsPlaying ? TimeSpan.FromSeconds(2) : lyrics.UntilNext(position) is { } soon ? soon / Math.Max(0.1, media.Rate) : (TimeSpan?)null;
        if (wait is not { } until) return;
        _next.Interval = TimeSpan.FromMilliseconds(Math.Clamp(until.TotalMilliseconds + 5, 15, 10_000));
        _next.Start();
    }

    /// <summary>Ukuran, latar, dan warna hurufnya menurut pengaturan.</summary>
    private void Dress(AppSettings s)
    {
        string look = $"{s.LyricsBack}|{s.LyricsInk}|{s.LyricsHeader}|{s.FloatingLyricsLocked}|{s.LyricsSize}|{s.LyricsLines}|{s.LyricsWidth}|{s.LyricsCentered}|{s.LyricsBlur}|{s.LyricsBackOpacity}|{s.Accent}|{Theme.IsLight}|{Theme.Tone.Top}|{_app.Media.CoverTone}|{_app.Media.Cover?.GetHashCode()}";
        if (look == _dressed) return;
        bool first = _dressed.Length == 0;
        _dressed = look;

        bool solid = s.LyricsBack == LyricsBack.Solid, light = solid && Theme.IsLight;
        var ground = solid ? Theme.Tone.Top : new Rgb(0x12, 0x13, 0x18);
        var ink = s.LyricsInk switch
        {
            LyricsInk.Accent => Clear(Rgb.Parse(s.Accent), ground, light),
            LyricsInk.Cover when _app.Media.CoverTone is { } cover => Clear(cover, ground, light),
            _ => light ? Theme.Tone.Text : new Rgb(255, 255, 255),
        };
        int before = (s.LyricsLines - 1) / 2;
        Words.Dress(s.LyricsSize, before, s.LyricsLines - 1 - before, s.LyricsCentered, s.LyricsBlur, s.LyricsBack == LyricsBack.None, Color.FromRgb(ink.R, ink.G, ink.B));
        bool header = s.LyricsHeader != LyricsHeader.Never;
        Header.Show(header);
        (Width, Height) = (s.LyricsWidth, Math.Ceiling(Words.Span + Edge + (header ? HeaderTall : 0)));
        if (IsVisible && !first) Place(Left, Top);
        // Baris di tepi memudar, bukan terpotong.
        double tall = Words.Span, soft = Math.Min(26, s.LyricsSize * 0.8);
        Words.OpacityMask = s.LyricsLines == 1 ? null : new LinearGradientBrush([new(Colors.Transparent, 0), new(Colors.Black, soft / tall), new(Colors.Black, 1 - soft / tall), new(Colors.Transparent, 1)], 90);

        double strength = s.LyricsBackOpacity / 100.0;
        Tint.BorderBrush = s.LyricsBack == LyricsBack.None ? null : light ? (Brush)FindResource("Track") : DarkRim;
        Plate.Show(s.LyricsBack == LyricsBack.Glass);
        Plate.Opacity = Math.Min(1, 0.25 + strength * 0.75);
        Tint.Background = s.LyricsBack switch
        {
            LyricsBack.Glass => new SolidColorBrush(Color.FromArgb((byte)(90 + 80 * strength), 0x0C, 0x0D, 0x12)),
            LyricsBack.Solid => new SolidColorBrush(Color.FromArgb((byte)(255 * strength), ground.R, ground.G, ground.B)),
            _ => null,
        };
        if (s.LyricsBack == LyricsBack.Glass) _ = GlassAsync();
        Background = s.FloatingLyricsLocked ? Brushes.Transparent : Catch;
        Header.Background = s.LyricsBack == LyricsBack.None ? Pill : Brushes.Transparent;
        Resources["Fg"] = light ? new SolidColorBrush(Color.FromRgb(Theme.Tone.Text.R, Theme.Tone.Text.G, Theme.Tone.Text.B)) : White;
        ShowHeader();
    }

    /// <summary>Warna yang cukup kontras di atas latarnya.</summary>
    private static Rgb Clear(Rgb color, Rgb ground, bool light)
    {
        var goal = light ? new Rgb(0, 0, 0) : new Rgb(255, 255, 255);
        for (double k = 0; k < 1; k += 0.05) if (color.Mix(goal, k) is var fitted && fitted.Contrast(ground) >= 8) return fitted;
        return goal;
    }

    private async Task GlassAsync()
    {
        var cover = _app.Media.Cover;
        if (cover == _glassOf && _glass is not null) { Plate.Background = _glass; return; }
        _glassOf = cover;
        if (cover is not BitmapSource picture) { Plate.Background = _glass = null; return; }
        var soft = await Painter.Run(() =>
        {
            const int width = 120, height = 60;
            var pixels = Images.Fill(picture, width, height);
            Blur.Soften(pixels, width, height, 13);
            return Images.FromPixels(pixels, width, height);
        });
        if (cover != _app.Media.Cover) return;
        _glass = new ImageBrush(soft) { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(Plate, BitmapScalingMode.HighQuality);
        Plate.Background = _glass;
    }

    private void ShowHeader()
    {
        var s = _app.Settings.Current;
        bool show = s.LyricsHeader == LyricsHeader.Always || s.LyricsHeader == LyricsHeader.Hover && !s.FloatingLyricsLocked && (IsMouseOver || Pointed);
        Header.IsHitTestVisible = show;
        Controls.Show(!s.FloatingLyricsLocked);
        if (show == _headed) return;
        _headed = show;
        Header.Play(OpacityProperty, show ? 1 : 0, show ? 160 : 260);
    }

    private void Reveal(bool show)
    {
        if (show == _wanted) return;
        _wanted = show;
        Box.Play(OpacityProperty, show ? 1 : 0, show ? 320 : 240, new CubicEase { EasingMode = EasingMode.EaseOut }, done: () => { if (!_wanted && IsVisible) Hide(); });
    }

    // Posisi tersimpan bisa berada di monitor yang sudah dilepas, atau jendelanya baru saja membesar.
    private void Place(double? x, double? y)
    {
        if (IsOffscreen) { (Left, Top) = (-20000, 0); return; }
        var area = SystemParameters.WorkArea;
        double left = SystemParameters.VirtualScreenLeft, top = SystemParameters.VirtualScreenTop, right = left + SystemParameters.VirtualScreenWidth, bottom = top + SystemParameters.VirtualScreenHeight;
        bool valid = x is { } a && y is { } b && a > left - Width / 2 && a < right - Width / 2 && b > top - Height / 2 && b < bottom - Height / 2;
        Left = valid ? Math.Clamp(x!.Value, left, Math.Max(left, right - Width)) : area.Left + (area.Width - Width) / 2;
        Top = valid ? Math.Clamp(y!.Value, top, Math.Max(top, bottom - Height)) : area.Bottom - Height - 24;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
