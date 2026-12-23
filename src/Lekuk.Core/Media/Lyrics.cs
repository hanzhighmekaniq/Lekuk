using System.Globalization;
using System.Text.RegularExpressions;

namespace Lekuk.Core.Media;

public readonly record struct LyricLine(TimeSpan Time, string Text);

/// <summary>Lirik sinkron, atau lirik polos bila <see cref="IsSynced"/> salah.</summary>
public sealed partial class Lyrics
{
    private Lyrics(LyricLine[] lines, bool synced) => (Lines, IsSynced) = (lines, synced);

    public IReadOnlyList<LyricLine> Lines { get; }
    public bool IsSynced { get; }

    public static Lyrics? FromPlain(string? text)
    {
        var lines = (text ?? "").Split('\n').Select(l => new LyricLine(TimeSpan.Zero, l.Trim())).ToArray();
        return lines.All(l => l.Text.Length == 0) ? null : new(lines, false);
    }

    public static Lyrics? FromLrc(string? text)
    {
        var lines = new List<LyricLine>();
        double offset = 0;
        foreach (string raw in (text ?? "").Split('\n'))
        {
            string line = raw.Trim();
            if (OffsetTag().Match(line) is { Success: true } o)
            {
                offset = double.Parse(o.Groups[1].Value, CultureInfo.InvariantCulture);
                continue;
            }
            var stamps = TimeTag().Matches(line);
            if (stamps.Count == 0) continue;
            string words = WordTag().Replace(line[(stamps[^1].Index + stamps[^1].Length)..], "").Trim();
            foreach (Match m in stamps)
                lines.Add(new(TimeSpan.FromMinutes(int.Parse(m.Groups[1].Value))
                    + TimeSpan.FromSeconds(double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture)), words));
        }
        if (lines.All(l => l.Text.Length == 0)) return null;
        // Tag offset positif berarti lirik tampil lebih awal.
        return new([.. lines.Select(l => l with { Time = Max(l.Time - TimeSpan.FromMilliseconds(offset)) }).OrderBy(l => l.Time)], true);
    }

    /// <summary>Indeks baris yang sedang dinyanyikan, atau -1 sebelum baris pertama.</summary>
    public int IndexAt(TimeSpan position)
    {
        int low = 0, high = Lines.Count - 1, found = -1;
        while (low <= high)
        {
            int mid = (low + high) / 2;
            if (Lines[mid].Time <= position) { found = mid; low = mid + 1; }
            else high = mid - 1;
        }
        return found;
    }

    /// <summary>Lama sampai baris berikutnya, atau null bila tidak ada lagi.</summary>
    public TimeSpan? UntilNext(TimeSpan position)
    {
        int next = IndexAt(position) + 1;
        return IsSynced && next < Lines.Count ? Lines[next].Time - position : null;
    }

    private static TimeSpan Max(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t;

    [GeneratedRegex(@"\G\s*\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]")] private static partial Regex TimeTag();
    [GeneratedRegex(@"^\[offset:\s*([+-]?\d+)\s*\]$", RegexOptions.IgnoreCase)] private static partial Regex OffsetTag();
    [GeneratedRegex(@"<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>")] private static partial Regex WordTag();
}
