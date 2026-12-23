using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Kotak lirik yang bisa digeser. Bangun hanya saat baris berganti.</summary>
public partial class FloatingLyrics : Window
{
    private readonly AppServices _app;
    private readonly DispatcherTimer _next = new();

    public FloatingLyrics(AppServices app)
    {
        _app = app;
        InitializeComponent();
        _next.Tick += (_, _) => Update();
        _app.Media.Changed += Update;
        _app.Settings.Changed += Update;
        _app.FullscreenChanged += Update;
        Box.MouseLeftButtonDown += (_, _) =>
        {
            DragMove();
            _app.Settings.Update(s => (s.FloatingLyricsX, s.FloatingLyricsY) = (Left, Top));
        };
        SourceInitialized += (_, _) => { OverlayWindow.MakeOverlay(Handle); Ui.Guard.Keep(this); };
    }

    private nint Handle => new WindowInteropHelper(this).Handle;

    public void Update()
    {
        _next.Stop();
        var s = _app.Settings.Current;
        var lyrics = _app.Media.Lyrics;
        if (!s.FloatingLyrics || _app.IsFullscreen || lyrics is not { IsSynced: true } || _app.Media.Current is not { IsPlaying: true })
        {
            if (IsVisible) Hide();
            return;
        }

        var position = _app.Media.LyricPosition;
        int index = lyrics.IndexAt(position);
        Now.Text = index >= 0 && lyrics.Lines[index].Text.Length > 0 ? lyrics.Lines[index].Text : "♪";
        Next.Text = index + 1 < lyrics.Lines.Count ? lyrics.Lines[index + 1].Text : "";
        if (!IsVisible)
        {
            Place(s.FloatingLyricsX, s.FloatingLyricsY);
            Show();
        }
        OverlayWindow.SetClickThrough(Handle, s.FloatingLyricsLocked);
        if (lyrics.UntilNext(position) is { } wait)
        {
            _next.Interval = TimeSpan.FromMilliseconds(Math.Clamp(wait.TotalMilliseconds + 5, 15, 10_000));
            _next.Start();
        }
    }

    // Posisi tersimpan bisa berada di monitor yang sudah dilepas.
    private void Place(double? x, double? y)
    {
        var area = SystemParameters.WorkArea;
        bool valid = x is not null && y is not null
            && x > SystemParameters.VirtualScreenLeft - Width / 2 && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width / 2
            && y > SystemParameters.VirtualScreenTop - Height / 2 && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height / 2;
        Left = valid ? x!.Value : area.Left + (area.Width - Width) / 2;
        Top = valid ? y!.Value : area.Bottom - Height - 24;
    }
}
