using System.Runtime.InteropServices;
using Lekuk.Core.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Lekuk.Windows;

/// <summary>Mengikuti pemutar musik apa pun yang terdaftar di kontrol media Windows.</summary>
public sealed class MediaWatcher : IDisposable
{
    private readonly SemaphoreSlim _reading = new(1);
    private readonly Lock _gate = new();
    private Manager? _manager;
    private Session? _session;
    private int _pending;
    private volatile bool _disposed, _sessionsChanged = true;
    private System.Threading.Timer? _rescan;

    /// <summary>Dipanggil dari thread latar. Media null berarti tidak ada pemutar.</summary>
    public event Action<MediaInfo?, byte[]?>? Changed;

    public async Task StartAsync()
    {
        try
        {
            _manager = await Manager.RequestAsync();
            if (_disposed) return;
            // Sebagian pemutar baru mengisi metadata setelah peristiwa awal, atau
            // mulai bermain tanpa mengubah sesi aktif Windows.
            _rescan = new System.Threading.Timer(_ => Queue(), null, Timeout.Infinite, Timeout.Infinite);
            _manager.SessionsChanged += (_, _) => { _sessionsChanged = true; Queue(); };
            _manager.CurrentSessionChanged += (_, _) => { _sessionsChanged = true; Queue(); };
            Queue();
        }
        catch (Exception ex) when (IsGone(ex)) { }
    }

    public Task PlayPause() => Send(s => s.TryTogglePlayPauseAsync().AsTask());
    public Task Pause() => Send(s => s.TryPauseAsync().AsTask());
    public Task Play() => Send(s => s.TryPlayAsync().AsTask());
    public Task Next() => Send(s => s.TrySkipNextAsync().AsTask());
    public Task Previous() => Send(s => s.TrySkipPreviousAsync().AsTask());
    public Task Seek(TimeSpan position) => Send(s => s.TryChangePlaybackPositionAsync(position.Ticks).AsTask());

    private async Task Send(Func<Session, Task<bool>> command)
    {
        if (_session is not { } session) return;
        try { await command(session); }
        catch (Exception ex) when (IsGone(ex)) { }
        Queue();
    }

    // Satu pergantian lagu memicu banyak event; cukup dibaca sekali setelah reda.
    private void Queue()
    {
        if (_disposed || Interlocked.Exchange(ref _pending, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(60);
            await _reading.WaitAsync();
            Interlocked.Exchange(ref _pending, 0);
            try { if (!_disposed) await ReadAsync(); }
            finally { _reading.Release(); }
        });
    }

    private async Task ReadAsync()
    {
        try
        {
            Follow(Pick());
            if (_session is not { } session) { Changed?.Invoke(null, null); return; }
            _rescan?.Change(3500, Timeout.Infinite);

            var now = DateTimeOffset.Now;
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            var properties = await session.TryGetMediaPropertiesAsync();
            if (properties is null || string.IsNullOrWhiteSpace(properties.Title)) { Changed?.Invoke(null, null); return; }

            var info = new MediaInfo(session.SourceAppUserModelId, properties.Title.Trim(),
                (properties.Artist is { Length: > 0 } artist ? artist : properties.AlbumArtist ?? "").Trim(), (properties.AlbumTitle ?? "").Trim())
            {
                IsPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                CanSeek = playback.Controls.IsPlaybackPositionEnabled && timeline.EndTime > timeline.StartTime,
                CanNext = playback.Controls.IsNextEnabled,
                CanPrevious = playback.Controls.IsPreviousEnabled,
                Duration = timeline.EndTime - timeline.StartTime,
                Position = timeline.Position - timeline.StartTime,
                PositionAt = MediaInfo.PlaybackUpdate(timeline.LastUpdatedTime, now,
                    timeline.Position - timeline.StartTime, timeline.EndTime - timeline.StartTime),
                Rate = playback.PlaybackRate is double rate and > 0 ? rate : 1,
            };
            byte[]? cover = await CoverAsync(properties.Thumbnail);
            if (_disposed) return;
            _rescan?.Change(info.IsPlaying && info.Duration > TimeSpan.Zero && info.Artist.Length > 0 ? Timeout.Infinite : 3500, Timeout.Infinite);
            Changed?.Invoke(info, cover);
        }
        catch (Exception ex) when (IsGone(ex))
        {
            if (_disposed) return;
            _sessionsChanged = true;
            _rescan?.Change(3500, Timeout.Infinite);
            Changed?.Invoke(null, null);
        }
    }

    private Session? Pick()
    {
        if (_manager is null) return null;
        var sessions = _manager.GetSessions();
        var playing = sessions.Where(IsPlaying).ToList();
        // Tetap pada pemutar yang sama selama bisa. Kalau tidak, menjeda lagu lalu menekan putar bisa mengenai aplikasi lain.
        return playing.FirstOrDefault(IsFollowed) ?? playing.FirstOrDefault()
            ?? sessions.FirstOrDefault(IsFollowed) ?? _manager.GetCurrentSession();

        static bool IsPlaying(Session s) =>
            s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        bool IsFollowed(Session s) => _session is { } current && s.SourceAppUserModelId == current.SourceAppUserModelId;
    }

    private void Follow(Session? next)
    {
        lock (_gate)
        {
            // Satu aplikasi bisa mengganti sesinya, jadi nama yang sama belum tentu objek yang sama.
            if (!_sessionsChanged && ReferenceEquals(_session, next)) return;
            _sessionsChanged = false;
            if (_session is { } old)
            {
                old.MediaPropertiesChanged -= OnProperties;
                old.PlaybackInfoChanged -= OnPlayback;
                old.TimelinePropertiesChanged -= OnTimeline;
            }
            _session = _disposed ? null : next;
            if (_session is null) return;
            _session.MediaPropertiesChanged += OnProperties;
            _session.PlaybackInfoChanged += OnPlayback;
            _session.TimelinePropertiesChanged += OnTimeline;
        }
    }

    private void OnProperties(Session s, MediaPropertiesChangedEventArgs e) => Queue();
    private void OnPlayback(Session s, PlaybackInfoChangedEventArgs e) => Queue();
    private void OnTimeline(Session s, TimelinePropertiesChangedEventArgs e) => Queue();

    private static async Task<byte[]?> CoverAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null) return null;
        try
        {
            using var stream = await reference.OpenReadAsync();
            if (stream.Size is 0 or > 20_000_000) return null;
            var bytes = new byte[stream.Size];
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch (Exception ex) when (IsGone(ex)) { return null; }
    }

    // Pemutar bisa ditutup kapan saja di tengah pembacaan.
    private static bool IsGone(Exception ex) =>
        ex is COMException or InvalidOperationException or UnauthorizedAccessException or IOException or NullReferenceException or TaskCanceledException;

    public void Dispose()
    {
        _disposed = true;
        Interlocked.Exchange(ref _rescan, null)?.Dispose();
        Follow(null);
    }
}
