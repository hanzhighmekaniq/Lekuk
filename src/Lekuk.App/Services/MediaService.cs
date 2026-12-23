using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Media;
using Lekuk.Windows;

namespace Lekuk.App;

public enum LyricsState { None, Loading, Found, NotFound, Instrumental, Offline, Disabled, NotSong }

/// <summary>Lagu yang diputar beserta liriknya.</summary>
public sealed class MediaService : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly SettingsService _settings;
    private readonly MediaWatcher _watcher = new();
    private readonly LrcLib _library;
    private CancellationTokenSource? _search;
    private byte[]? _coverBytes;
    private bool _online;
    private (TimeSpan Position, DateTimeOffset At)? _seek;

    public MediaService(SettingsService settings, HttpClient http, string folder)
    {
        _settings = settings;
        _library = new(http, Path.Combine(folder, "lirik"));
        _online = settings.Current.LyricsOnline;
        settings.Changed += () =>
        {
            if (_online == settings.Current.LyricsOnline) return;
            _online = settings.Current.LyricsOnline;
            _ = FindLyricsAsync();
        };
    }

    public MediaInfo? Current { get; private set; }
    public ImageSource? Cover { get; private set; }
    public Lyrics? Lyrics { get; private set; }
    public LyricsState LyricsState { get; private set; }

    public event Action? Changed;

    public void Start()
    {
        _watcher.Changed += (info, cover) => _dispatcher.BeginInvoke(() => Set(info, cover));
        _ = _watcher.StartAsync();
    }

    public void Set(MediaInfo? info, byte[]? cover)
    {
        bool newTrack = info?.TrackKey != Current?.TrackKey
            || (info is not null && Math.Abs((info.Duration - Current!.Duration).TotalSeconds) > 2);
        if (newTrack || DateTimeOffset.Now - _seek?.At > TimeSpan.FromSeconds(10)) _seek = null;
        Current = _seek is { } seek ? info?.AfterSeek(seek.Position, seek.At) : info;
        if (!Same(cover, _coverBytes)) (_coverBytes, Cover) = (cover, Images.Decode(cover, 320));
        if (newTrack) _ = FindLyricsAsync();
        Changed?.Invoke();
    }

    public void Retry() => _ = FindLyricsAsync();

    public void ShowLyrics(Lyrics? lyrics, LyricsState state)
    {
        (Lyrics, LyricsState) = (lyrics, state);
        Changed?.Invoke();
    }

    public Task PlayPause() => _watcher.PlayPause();
    public Task Pause() => _watcher.Pause();
    public Task Play() => _watcher.Play();
    public Task Next() => _watcher.Next();
    public Task Previous() => _watcher.Previous();

    public Task Seek(TimeSpan position)
    {
        _seek = (position, DateTimeOffset.Now);
        Current = Current?.AfterSeek(position, _seek.Value.At);
        return _watcher.Seek(position);
    }

    /// <summary>Posisi untuk mencocokkan lirik, setelah koreksi waktu pengguna.</summary>
    public TimeSpan LyricPosition => Current is { } c
        ? c.PositionNow(DateTimeOffset.Now) - TimeSpan.FromMilliseconds(_settings.Current.LyricsOffsetMs) : TimeSpan.Zero;

    private async Task FindLyricsAsync()
    {
        _search?.Cancel();
        if (Current is not { } media) { ShowLyrics(null, LyricsState.None); return; }
        if (!_settings.Current.LyricsOnline) { ShowLyrics(null, LyricsState.Disabled); return; }

        var cancel = (_search = new CancellationTokenSource()).Token;
        ShowLyrics(null, LyricsState.Loading);
        try
        {
            await Task.Delay(500, cancel); // durasi sering menyusul sesaat setelah judul
            media = Current ?? media;
            if (!LyricsQuery.LooksLikeSong(media)) { ShowLyrics(null, LyricsState.NotSong); return; }
            var found = await Task.Run(() => _library.FindAsync(media, cancel), cancel);
            if (cancel.IsCancellationRequested) return;
            if (found?.Lyrics is { } lyrics) ShowLyrics(lyrics, LyricsState.Found);
            else ShowLyrics(null, found?.Instrumental == true ? LyricsState.Instrumental : LyricsState.NotFound);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            if (!cancel.IsCancellationRequested) ShowLyrics(null, LyricsState.Offline);
        }
    }

    private static bool Same(byte[]? a, byte[]? b) =>
        ReferenceEquals(a, b) || (a is not null && b is not null && a.AsSpan().SequenceEqual(b));

    public void Dispose()
    {
        _search?.Cancel();
        _watcher.Dispose();
    }
}
