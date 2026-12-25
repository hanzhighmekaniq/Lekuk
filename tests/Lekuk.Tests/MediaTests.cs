using System.Net;
using Lekuk.Core.Media;

namespace Lekuk.Tests;

public sealed class MediaTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("lekuk-lirik-").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static TimeSpan Sec(double s) => TimeSpan.FromSeconds(s);
    private static MediaInfo Song(string title, string artist, string album = "", double seconds = 200) =>
        new("Spotify.exe", title, artist, album) { Duration = Sec(seconds) };

    [Fact]
    public void Lrc_handles_repeats_offset_words_and_noise()
    {
        var l = Lyrics.FromLrc("[ar:Seseorang]\n[offset:+500]\n[00:10.00][01:10.5] Reff\r\n[00:05:20] <00:05.30>Awal <00:05.90>lagi\nbukan lirik")!;
        Assert.True(l.IsSynced);
        Assert.Equal([4.7, 9.5, 70.0], l.Lines.Select(x => x.Time.TotalSeconds));
        Assert.Equal(["Awal lagi", "Reff", "Reff"], l.Lines.Select(x => x.Text));
    }

    [Fact]
    public void Preview_ignores_bad_stamps_and_preserves_plain_text()
    {
        var timed = Lyrics.FromLrc("[offset:99999999999999]\n[00:99]X\n\uFEFF[00:01.00]A")!;
        Assert.Single(timed.Lines);
        Assert.Equal(0, timed.PreviewIndex(Sec(1), Sec(10)));
        var plain = Lyrics.FromPlain("\nA\n\nB\n")!;
        Assert.False(plain.IsSynced);
        Assert.Equal(1, plain.PreviewIndex(Sec(-1), Sec(10)));
        Assert.Equal(3, plain.PreviewIndex(Sec(5), Sec(10)));
        Assert.Equal(3, plain.PreviewIndex(Sec(11), Sec(10)));
        Assert.Equal(1, plain.PreviewIndex(Sec(3), TimeSpan.Zero));
    }

    [Fact]
    public async Task Empty_results_do_not_hide_a_valid_later_match()
    {
        var server = new FakeHttp(path => path.StartsWith("/api/get") ? """{"syncedLyrics":"[bad]"}"""
            : """[{"duration":200,"syncedLyrics":"[00:01] "},{"duration":201,"plainLyrics":"AB"}]""");
        var library = new LrcLib(new HttpClient(server), _folder);
        var result = await library.FindAsync(Song("x", "y"), default);
        Assert.Equal("AB", Assert.Single(result!.Lyrics!.Lines).Text);
    }

    [Theory]
    [InlineData(0, -1, 5.0)]
    [InlineData(5, 0, 5.0)]
    [InlineData(9.99, 0, 0.01)]
    [InlineData(10, 1, null)]
    [InlineData(999, 1, null)]
    public void Lrc_finds_current_line(double at, int index, double? next)
    {
        var l = Lyrics.FromLrc("[00:05.00]A\n[00:10.00]B")!;
        Assert.Equal(index, l.IndexAt(Sec(at)));
        Assert.Equal(next, l.UntilNext(Sec(at)) is { } n ? Math.Round(n.TotalSeconds, 2) : null);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[00:01.00]\n[00:02.00] ")]
    public void Empty_lyrics_are_null(string? text) => Assert.Null(Lyrics.FromLrc(text));

    [Fact]
    public void Position_moves_only_while_playing_and_stays_in_range()
    {
        var t = DateTimeOffset.UnixEpoch;
        var m = Song("a", "b", seconds: 100) with { Position = Sec(90), PositionAt = t, IsPlaying = true };
        Assert.Equal(Sec(95), m.PositionNow(t + Sec(5)));
        Assert.Equal(Sec(100), m.PositionNow(t + Sec(50)));
        Assert.Equal(Sec(90), (m with { IsPlaying = false }).PositionNow(t + Sec(50)));
        Assert.Equal(t, MediaInfo.TrustedUpdate(DateTimeOffset.MinValue, t));
        Assert.Equal(t, MediaInfo.PlaybackUpdate(t - Sec(600), t, Sec(10), Sec(200)));
        Assert.Equal(t - Sec(5), MediaInfo.PlaybackUpdate(t - Sec(5), t, Sec(10), Sec(200)));
    }

    [Fact]
    public void Seek_target_holds_until_player_reports_again()
    {
        var t = DateTimeOffset.UnixEpoch;
        var old = Song("a", "b") with { Position = Sec(10), PositionAt = t, IsPlaying = true };
        Assert.Equal(Sec(102), old.AfterSeek(Sec(100), t + Sec(5)).PositionNow(t + Sec(7)));
        var fresh = old with { Position = Sec(101), PositionAt = t + Sec(6) };
        Assert.Same(fresh, fresh.AfterSeek(Sec(100), t + Sec(5)));
    }

    [Theory]
    [InlineData("Yellow", "Coldplay", "Parachutes", "Yellow|Coldplay")]
    [InlineData("Coldplay - Yellow (Official Video)", "Coldplay", "", "Yellow|Coldplay")]
    [InlineData("Dewa 19 - Kangen [Official Music Video]", "Aquarius Musikindo", "", "Kangen|Dewa 19")]
    [InlineData("Sempurna (feat. Seseorang)", "Andra - Topic", "", "Sempurna|Andra")]
    [InlineData("Hati-Hati di Jalan", "Tulus", "Manusia", "Hati-Hati di Jalan|Tulus")]
    public void Query_first_candidate(string title, string artist, string album, string expected)
    {
        var q = LyricsQuery.From(Song(title, artist, album))[0];
        Assert.Equal(expected, $"{q.Track}|{q.Artist}");
    }

    [Theory]
    [InlineData("Spotify.exe", "Yellow", "Coldplay", 267, true)]
    [InlineData("Chrome", "Dewa 19 - Kangen (Official Video)", "Aquarius", 300, true)]
    [InlineData("Chrome", "Video dari media sosial", "", 102, false)]
    [InlineData("MSEdge", "Lihat https://contoh.id ya", "Seseorang", 102, false)]
    [InlineData("Spotify.exe", "Siniar panjang", "Penyiar", 5400, false)]
    public void Only_songs_are_searched(string app, string title, string artist, double seconds, bool expected) =>
        Assert.Equal(expected, LyricsQuery.LooksLikeSong(new(app, title, artist, "") { Duration = Sec(seconds) }));

    [Fact]
    public async Task Falls_back_to_search_picks_closest_and_caches()
    {
        var server = new FakeHttp(path => path.StartsWith("/api/get") ? null : """
            [{"duration":300,"syncedLyrics":"[00:01.00]jauh"},
             {"duration":202,"plainLyrics":"polos"},
             {"duration":203,"syncedLyrics":"[00:01.00]pas"}]
            """);
        var lib = new LrcLib(new HttpClient(server), _folder);
        var found = await lib.FindAsync(Song("Lagu", "Artis"), default);
        Assert.Equal("pas", found!.Lyrics!.Lines[0].Text);
        int calls = server.Calls;
        Assert.Equal("pas", (await lib.FindAsync(Song("Lagu", "Artis"), default))!.Lyrics!.Lines[0].Text);
        Assert.Equal(calls, server.Calls);
    }

    [Fact]
    public async Task Unknown_song_returns_null_but_server_error_throws()
    {
        Assert.Null(await new LrcLib(new HttpClient(new FakeHttp(_ => null)), _folder).FindAsync(Song("x", "y"), default));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new LrcLib(new HttpClient(new FakeHttp(_ => "", HttpStatusCode.InternalServerError)), _folder).FindAsync(Song("x", "z"), default));
    }

    [Theory]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("C:\\Apps\\Pemutar.exe", "Pemutar")]
    public void App_names(string id, string name) => Assert.Equal(name, MediaInfo.AppName(id));
}

/// <summary>Server tiruan; null berarti 404.</summary>
internal sealed class FakeHttp(Func<string, string?> reply, HttpStatusCode ok = HttpStatusCode.OK) : HttpMessageHandler
{
    public int Calls { get; private set; }
    public List<string> Bodies { get; } = [];
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        Calls++;
        Requests.Add(request);
        if (request.Content is not null) Bodies.Add(await request.Content.ReadAsStringAsync(cancel));
        string? body = reply(request.RequestUri!.PathAndQuery);
        return new(body is null ? HttpStatusCode.NotFound : ok) { Content = new StringContent(body ?? "") };
    }
}
