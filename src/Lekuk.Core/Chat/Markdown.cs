using System.Text;
using System.Text.RegularExpressions;

namespace Lekuk.Core.Chat;

public enum BlockKind { Paragraph, Heading, Bullet, Number, Quote, Code, Rule }

/// <param name="Level">Tingkat judul, atau kedalaman daftar mulai dari 0.</param>
/// <param name="Mark">Nomor pada daftar bernomor, atau bahasa pada blok kode.</param>
public sealed record MarkdownBlock(BlockKind Kind, string Text, int Level = 0, string Mark = "");

public sealed record MarkdownSpan(string Text, bool Bold = false, bool Italic = false, bool Code = false, string? Link = null);

/// <summary>Pembaca Markdown sederhana untuk jawaban AI; aman dipakai pada teks yang belum selesai ditulis.</summary>
public static partial class Markdown
{
    public static IReadOnlyList<MarkdownBlock> Parse(string text)
    {
        var blocks = new List<MarkdownBlock>();
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var paragraph = new StringBuilder();

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd(), trimmed = line.TrimStart();
            int indent = line.Length - trimmed.Length;
            if (Fence().Match(trimmed) is { Success: true } fence)
            {
                Flush();
                string mark = fence.Groups[1].Value;
                var code = new StringBuilder();
                while (++i < lines.Length && !(lines[i].Trim() is var end && end.StartsWith(mark, StringComparison.Ordinal) && end.Trim(mark[0]).Length == 0))
                    code.Append(code.Length > 0 ? "\n" : "").Append(Unindent(lines[i].TrimEnd(), indent));
                blocks.Add(new(BlockKind.Code, code.ToString(), Mark: fence.Groups[2].Value.Trim()));
            }
            else if (trimmed.Length == 0) Flush();
            else if (Rule().IsMatch(trimmed)) { Flush(); blocks.Add(new(BlockKind.Rule, "")); }
            else if (Heading().Match(trimmed) is { Success: true } heading) Add(BlockKind.Heading, heading.Groups[2].Value.TrimEnd('#', ' '), heading.Groups[1].Length);
            else if (Bullet().Match(trimmed) is { Success: true } bullet) Add(BlockKind.Bullet, bullet.Groups[1].Value, Depth(indent));
            else if (Number().Match(trimmed) is { Success: true } number) Add(BlockKind.Number, number.Groups[2].Value, Depth(indent), number.Groups[1].Value + ".");
            else if (trimmed[0] == '>')
            {
                string quote = trimmed[1..].TrimStart();
                if (paragraph.Length == 0 && blocks is [.., { Kind: BlockKind.Quote } last]) blocks[^1] = last with { Text = last.Text + "\n" + quote };
                else Add(BlockKind.Quote, quote);
            }
            else if (trimmed[0] == '|')
            {
                Flush();
                var rows = new List<string>();
                for (; i < lines.Length && lines[i].TrimStart().StartsWith('|'); i++) rows.Add(lines[i].Trim());
                i--;
                blocks.Add(new(BlockKind.Code, Table(rows)));
            }
            // Baris menjorok tepat di bawah butir daftar masih bagian dari butir itu.
            else if (indent >= 2 && paragraph.Length == 0 && i > 0 && lines[i - 1].Trim().Length > 0 && blocks is [.., { Kind: BlockKind.Bullet or BlockKind.Number } item])
                blocks[^1] = item with { Text = item.Text + "\n" + trimmed };
            else paragraph.Append(paragraph.Length > 0 ? "\n" : "").Append(trimmed);
        }
        Flush();
        return blocks;

        void Flush()
        {
            if (paragraph.Length == 0) return;
            blocks.Add(new(BlockKind.Paragraph, paragraph.ToString()));
            paragraph.Clear();
        }
        void Add(BlockKind kind, string content, int level = 0, string mark = "") { Flush(); blocks.Add(new(kind, content, level, mark)); }
        static int Depth(int indent) => Math.Min(indent / 2, 3);
        static string Unindent(string line, int indent) => line[Math.Min(indent, line.Length - line.TrimStart().Length)..];
    }

    public static IReadOnlyList<MarkdownSpan> Inline(string text)
    {
        var spans = new List<MarkdownSpan>();
        Read(text, new(""));
        return spans;

        void Read(string part, MarkdownSpan style)
        {
            int at = 0;
            foreach (Match m in Spans().Matches(part))
            {
                if (m.Index > at) spans.Add(style with { Text = part[at..m.Index] });
                at = m.Index + m.Length;
                if (m.Groups["code"].Success) spans.Add(style with { Text = m.Groups["code"].Value.Trim(' '), Code = true });
                else if (m.Groups["bold"].Success) Read(m.Groups["bold"].Value, style with { Bold = true });
                else if (m.Groups["italic"].Success) Read(m.Groups["italic"].Value, style with { Italic = true });
                else if (m.Groups["label"].Success) spans.Add(style with { Text = m.Groups["label"].Value, Link = m.Groups["to"].Value });
                else spans.Add(style with { Text = m.Value, Link = m.Value });
            }
            if (at < part.Length) spans.Add(style with { Text = part[at..] });
        }
    }

    /// <summary>Tabel ditampilkan sebagai teks berjarak tetap dengan kolom yang diluruskan.</summary>
    private static string Table(List<string> rows)
    {
        var cells = rows.Where(r => !Divider().IsMatch(r)).Select(r => r.Trim('|').Split('|').Select(c => string.Concat(Inline(c.Trim()).Select(s => s.Text))).ToArray()).ToList();
        if (cells.Count == 0) return "";
        int[] widths = [.. Enumerable.Range(0, cells.Max(c => c.Length)).Select(n => cells.Max(c => n < c.Length ? c[n].Length : 0))];
        return string.Join("\n", cells.Select(c => string.Join("  ", c.Select((cell, n) => cell.PadRight(widths[n]))).TrimEnd()));
    }

    [GeneratedRegex("^(`{3,}|~{3,})([^`]*)$")] private static partial Regex Fence();
    [GeneratedRegex(@"^(#{1,6})\s+(.+)$")] private static partial Regex Heading();
    [GeneratedRegex(@"^[-*+•]\s+(.*)$")] private static partial Regex Bullet();
    [GeneratedRegex(@"^(\d{1,3})[.)]\s+(.*)$")] private static partial Regex Number();
    [GeneratedRegex(@"^([-*_])(\s*\1){2,}$")] private static partial Regex Rule();
    [GeneratedRegex(@"^\|?[\s:|-]*-[\s:|-]*$")] private static partial Regex Divider();
    [GeneratedRegex(@"(?<tick>`+)(?<code>.+?)(?<!`)\k<tick>(?!`)|\*\*(?=\S)(?<bold>.+?)(?<=\S)\*\*|__(?=\S)(?<bold>.+?)(?<=\S)__|(?<![\w*])\*(?=[^\s*])(?<italic>[^*]+?)(?<=\S)\*(?!\w)|(?<!\w)_(?=\S)(?<italic>[^_]+?)(?<=\S)_(?!\w)|\[(?<label>[^\]\n]+)\]\((?<to>https?://[^\s)]+)\)|https?://[^\s<>()\[\]]*[^\s<>()\[\].,;:!?'""*]", RegexOptions.Singleline)]
    private static partial Regex Spans();
}
