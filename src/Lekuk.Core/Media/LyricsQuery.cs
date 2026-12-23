using System.Text.RegularExpressions;

namespace Lekuk.Core.Media;

/// <summary>Judul dan artis yang sudah dibersihkan untuk pencarian lirik.</summary>
public sealed partial record LyricsQuery(string Track, string Artist, string Album, int Seconds)
{
    private static readonly string[] Browsers = ["chrome", "msedge", "brave", "firefox", "opera", "vivaldi", "arc"];

    /// <summary>
    /// Judul video biasa, misalnya dari media sosial, tidak perlu dikirim ke layanan lirik.
    /// Windows tidak membedakannya dari lagu, jadi dinilai dari bentuknya.
    /// </summary>
    public static bool LooksLikeSong(MediaInfo media)
    {
        bool browser = Browsers.Any(b => media.AppId.Contains(b, StringComparison.OrdinalIgnoreCase));
        return media.Title.Length is > 0 and <= 120 && !media.Title.Contains("://")
            && (media.Duration == TimeSpan.Zero || media.Duration.TotalSeconds is >= 40 and <= 1200)
            && (!browser || media.Artist.Length > 0);
    }

    /// <summary>Kandidat dari yang paling mungkin. Video di browser sering menulis "Artis - Judul (Official Video)".</summary>
    public static IReadOnlyList<LyricsQuery> From(MediaInfo media)
    {
        string title = Clean(media.Title), artist = CleanArtist(media.Artist);
        if (title.Length == 0) return [];
        int seconds = (int)Math.Round(media.Duration.TotalSeconds);
        var list = new List<LyricsQuery>();

        string[] parts = title.Split(" - ", 2, StringSplitOptions.TrimEntries);
        if (parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0)
        {
            list.Add(new(parts[1], parts[0], "", seconds));
            if (artist.Length > 0 && !Same(artist, parts[0])) list.Add(new(parts[0], parts[1], "", seconds));
        }
        if (artist.Length > 0) list.Insert(parts.Length == 2 && media.Album.Length == 0 ? list.Count : 0, new(title, artist, media.Album, seconds));
        else if (list.Count == 0) list.Add(new(title, "", "", seconds));
        return list;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Clean(string text) =>
        Spaces().Replace(Featuring().Replace(Noise().Replace(text, " "), ""), " ").Trim(' ', '-', '|');

    private static string CleanArtist(string text) =>
        Spaces().Replace(ArtistNoise().Replace(text, ""), " ").Trim(' ', '-', ',');

    [GeneratedRegex(@"[\(\[][^\)\]]*\b(official|video|audio|lyrics?|lirik|visuali[sz]er|mv|m/v|hd|hq|4k|remaster(ed)?|live|karaoke)\b[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();
    [GeneratedRegex(@"\s*[\(\[]?\b(feat|ft|featuring)\b\.?.*$", RegexOptions.IgnoreCase)] private static partial Regex Featuring();
    [GeneratedRegex(@"\s*-\s*Topic$|VEVO$|\s+Official$", RegexOptions.IgnoreCase)] private static partial Regex ArtistNoise();
    [GeneratedRegex(@"\s{2,}")] private static partial Regex Spaces();
}
