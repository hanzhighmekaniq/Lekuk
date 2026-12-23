namespace Lekuk.Core.Media;

/// <summary>Keadaan pemutar pada satu saat. Posisi sekarang dihitung, bukan ditanyakan terus-menerus.</summary>
public sealed record MediaInfo(string AppId, string Title, string Artist, string Album)
{
    public bool IsPlaying { get; init; }
    public bool CanSeek { get; init; }
    public bool CanNext { get; init; }
    public bool CanPrevious { get; init; }
    public TimeSpan Duration { get; init; }
    public TimeSpan Position { get; init; }
    public DateTimeOffset PositionAt { get; init; }
    public double Rate { get; init; } = 1;

    public string TrackKey => $"{Title}\n{Artist}\n{Album}";

    public TimeSpan PositionNow(DateTimeOffset now)
    {
        var position = IsPlaying ? Position + (now - PositionAt) * Rate : Position;
        if (position < TimeSpan.Zero) return TimeSpan.Zero;
        return Duration > TimeSpan.Zero && position > Duration ? Duration : position;
    }

    /// <summary>Pemutar sering terlambat melaporkan posisi setelah digeser; sampai itu terjadi, pakai posisi tujuan.</summary>
    public MediaInfo AfterSeek(TimeSpan position, DateTimeOffset at) =>
        PositionAt >= at ? this : this with { Position = position, PositionAt = at };

    /// <summary>Beberapa pemutar melaporkan waktu pembaruan yang kosong atau ngawur; pakai waktu saat dibaca.</summary>
    public static DateTimeOffset TrustedUpdate(DateTimeOffset reported, DateTimeOffset now) =>
        reported > now || now - reported > TimeSpan.FromHours(12) ? now : reported;

    public static string AppName(string appId)
    {
        string id = appId.ToLowerInvariant();
        foreach (var (key, name) in new[]
        {
            ("spotify", "Spotify"), ("chrome", "Chrome"), ("msedge", "Edge"), ("brave", "Brave"), ("firefox", "Firefox"),
            ("opera", "Opera"), ("vlc", "VLC"), ("zunemusic", "Media Player"), ("applemusic", "Apple Music"),
            ("foobar", "foobar2000"), ("itunes", "iTunes"), ("musicbee", "MusicBee"),
        })
            if (id.Contains(key)) return name;
        string last = appId.Split('!', '\\', '/')[^1];
        return last.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? last[..^4] : last;
    }
}
