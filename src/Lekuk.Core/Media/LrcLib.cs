using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lekuk.Core.Media;

public sealed record LyricsResult(Lyrics? Lyrics, bool Instrumental, string? Source);

/// <summary>Pencarian lirik di lrclib.net: pencocokan persis dulu, lalu pencarian bebas sebagai cadangan.</summary>
public sealed class LrcLib(HttpClient http, string cacheFolder)
{
    private const string Host = "https://lrclib.net/api/";
    private const int CloseEnoughSeconds = 4;

    private sealed record Item(
        [property: JsonPropertyName("duration")] double Duration,
        [property: JsonPropertyName("instrumental")] bool Instrumental,
        [property: JsonPropertyName("plainLyrics")] string? Plain,
        [property: JsonPropertyName("syncedLyrics")] string? Synced);

    /// <exception cref="HttpRequestException">Jaringan atau server bermasalah; boleh dicoba lagi nanti.</exception>
    public async Task<LyricsResult?> FindAsync(MediaInfo media, CancellationToken cancel)
    {
        string file = Path.Combine(cacheFolder, Hash(media) + ".json");
        if (ReadCache(file) is { } saved && ToResult(saved) is { } cached &&
            (cached.Instrumental || cached.Lyrics is not null)) return cached;

        Item? plain = null;
        foreach (var q in LyricsQuery.From(media))
        {
            var exact = await GetAsync<Item>($"get?{Args(q)}&duration={q.Seconds}", cancel);
            if (exact is not null)
            {
                var result = ToResult(exact);
                if (result.Instrumental || result.Lyrics is { IsSynced: true }) return Keep(exact);
                if (result.Lyrics is not null) plain ??= exact;
            }

            var found = await GetAsync<Item[]>($"search?{Args(q)}", cancel) ?? [];
            var near = found.Where(i => q.Seconds == 0 || Math.Abs(i.Duration - q.Seconds) <= CloseEnoughSeconds)
                .OrderBy(i => Math.Abs(i.Duration - q.Seconds)).ToArray();
            if (near.FirstOrDefault(i => Lyrics.FromLrc(i.Synced) is not null) is { } synced) return Keep(synced);
            plain ??= near.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.Plain));
        }
        return plain is null ? null : Keep(plain);

        LyricsResult Keep(Item item)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                Directory.CreateDirectory(cacheFolder);
                File.WriteAllText(file, JsonSerializer.Serialize(item));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return ToResult(item);
        }
    }

    private static LyricsResult ToResult(Item item) =>
        new(Lyrics.FromLrc(item.Synced) ?? Lyrics.FromPlain(item.Plain), item.Instrumental, "LRCLIB");

    private static Item? ReadCache(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Item>(File.ReadAllText(file)) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static string Args(LyricsQuery q)
    {
        string text = $"track_name={Uri.EscapeDataString(q.Track)}";
        if (q.Artist.Length > 0) text += $"&artist_name={Uri.EscapeDataString(q.Artist)}";
        if (q.Album.Length > 0) text += $"&album_name={Uri.EscapeDataString(q.Album)}";
        return text;
    }

    private async Task<T?> GetAsync<T>(string path, CancellationToken cancel) where T : class
    {
        using var response = await http.GetAsync(Host + path, cancel);
        // 400 muncul bila artis tidak diketahui; perlakukan seperti tidak ditemukan.
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
        response.EnsureSuccessStatusCode();
        try { return await JsonSerializer.DeserializeAsync<T>(await response.Content.ReadAsStreamAsync(cancel), cancellationToken: cancel); }
        catch (JsonException) { return null; }
    }

    private static string Hash(MediaInfo m) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes($"{m.TrackKey}\n{m.Duration.TotalSeconds:0}")))[..32];
}
