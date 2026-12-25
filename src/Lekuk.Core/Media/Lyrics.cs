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
            string line = raw.Trim().TrimStart('\uFEFF');
            if (OffsetTag().Match(line) is { Success: true } o)
            {
                if (int.TryParse(o.Groups[1].Value, CultureInfo.InvariantCulture, out int ms)) offset = ms;
                continue;
            }
            var stamps = TimeTag().Matches(line);
            if (stamps.Count == 0) continue;
            string words = WordTag().Replace(line[(stamps[^1].Index + stamps[^1].Length)..], "").Trim();
            foreach (Match m in stamps)
            {
                if (!int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out int minutes) ||
                    !double.TryParse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture, out double seconds) || seconds >= 60) continue;
                lines.Add(new(TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds), words));
            }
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

    /// <summary>Perkiraan untuk pratinjau lirik polos. Tidak mengubah penanda waktu asli.</summary>
    public int PreviewIndex(TimeSpan position, TimeSpan duration)
    {
        if (IsSynced) return IndexAt(position);
        int i = duration <= TimeSpan.Zero ? 0 : (int)(Math.Clamp(position / duration, 0, 1) * Lines.Count);
        i = Math.Min(i, Lines.Count - 1);
        while (i < Lines.Count - 1 && Lines[i].Text.Length == 0) i++;
        while (i > 0 && Lines[i].Text.Length == 0) i--;
        return i;
    }

    /// <summary>Lama sampai baris berikutnya, atau null bila tidak ada lagi.</summary>
    public TimeSpan? UntilNext(TimeSpan position)
    {
        int next = IndexAt(position) + 1;
        return IsSynced && next < Lines.Count ? Lines[next].Time - position : null;
    }

    /// <summary>Perkiraan lama satu baris dinyanyikan. Penanda waktu hanya ada di awal baris, jadi dihitung dari kecepatan bernyanyi lagu ini sendiri.</summary>
    public TimeSpan SungFor(int index)
    {
        if (!IsSynced || index < 0 || index >= Lines.Count || Lines[index].Text.Length == 0) return TimeSpan.Zero;
        double wanted = Lines[index].Text.Length * (_pace ??= Pace()) + 0.25;
        double room = index + 1 < Lines.Count ? (Lines[index + 1].Time - Lines[index].Time).TotalSeconds * 0.95 : wanted;
        return TimeSpan.FromSeconds(Math.Max(0, Math.Min(wanted, room)));
    }

    private double? _pace;

    // Nilai tengahnya tidak terpengaruh jeda musik yang panjang di antara dua baris.
    private double Pace()
    {
        var each = Enumerable.Range(0, Math.Max(0, Lines.Count - 1)).Where(i => Lines[i].Text.Length > 0 && Lines[i + 1].Time > Lines[i].Time)
            .Select(i => (Lines[i + 1].Time - Lines[i].Time).TotalSeconds / Lines[i].Text.Length).Order().ToArray();
        return each.Length == 0 ? 0.1 : Math.Clamp(each[each.Length / 2], 0.04, 0.24);
    }

    private static TimeSpan Max(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t;

    [GeneratedRegex(@"\G\s*\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]")] private static partial Regex TimeTag();
    [GeneratedRegex(@"^\[offset:\s*([+-]?\d+)\s*\]$", RegexOptions.IgnoreCase)] private static partial Regex OffsetTag();
    [GeneratedRegex(@"<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>")] private static partial Regex WordTag();
}
