using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Lekuk.Core.Desk;

public enum ScriptProblem { OldWord, Unknown, Broken, Empty }

public sealed class ScriptException(ScriptProblem problem) : Exception
{
    public ScriptProblem Problem => problem;
}

/// <summary>Membaca naskah prompter dari teks biasa atau dokumen Word.</summary>
public static partial class ScriptReader
{
    public static readonly string[] Types = [".txt", ".md", ".docx"];
    private const int MaxCharacters = 400_000;

    public static string Read(string name, Stream stream)
    {
        string text = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".docx" => Word(stream),
            ".doc" => throw new ScriptException(ScriptProblem.OldWord),
            ".txt" or ".md" => Plain(stream),
            _ => throw new ScriptException(ScriptProblem.Unknown),
        };
        text = Clean(text);
        return text.Length > 0 ? text : throw new ScriptException(ScriptProblem.Empty);
    }

    /// <summary>Baris baru seragam, tanpa deretan baris kosong yang panjang.</summary>
    public static string Clean(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\0", "").Trim('\uFEFF');
        text = ManyBlank().Replace(LineEnd().Replace(text, "\n"), "\n\n").Trim();
        return text.Length > MaxCharacters ? text[..MaxCharacters] : text;
    }

    public static int Words(string text) => Word().Count(text);

    public static TimeSpan Length(string text, int wordsPerMinute) => TimeSpan.FromMinutes(Words(text) / (double)Math.Max(1, wordsPerMinute));

    public static string Plain(Stream stream)
    {
        using var copy = new MemoryStream();
        var buffer = new byte[81920];
        while (copy.Length < MaxCharacters * 4 && stream.Read(buffer) is > 0 and var read) copy.Write(buffer, 0, read);
        return TextFile.Decode(copy.ToArray());
    }

    /// <summary>Hanya teksnya; gambar, komentar, dan bagian yang sudah dihapus di Word dilewati.</summary>
    public static string Word(Stream stream)
    {
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, true);
            using var part = (zip.GetEntry("word/document.xml") ?? throw new ScriptException(ScriptProblem.Broken)).Open();
            using var xml = XmlReader.Create(part, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 60_000_000, IgnoreComments = true });
            var text = new StringBuilder();
            while (xml.Read() && text.Length < MaxCharacters)
            {
                if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "p") text.Append('\n');
                if (xml.NodeType != XmlNodeType.Element) continue;
                switch (xml.LocalName)
                {
                    case "t" when !xml.IsEmptyElement: xml.Read(); if (xml.HasValue) text.Append(xml.Value); break;
                    case "tab": text.Append(' '); break;
                    case "br" or "cr": text.Append('\n'); break;
                    case "p" when xml.IsEmptyElement: text.Append('\n'); break;
                }
            }
            return text.ToString();
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException) { throw new ScriptException(ScriptProblem.Broken); }
    }

    [GeneratedRegex(@"[ \t]+\n")] private static partial Regex LineEnd();
    [GeneratedRegex(@"\n{3,}")] private static partial Regex ManyBlank();
    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}\p{M}'’-]*")] private static partial Regex Word();
}

/// <summary>Menebak penyandian berkas teks.</summary>
public static class TextFile
{
    /// <param name="partial">Hanya awal berkas yang dibaca, jadi huruf terakhirnya bisa terpotong.</param>
    public static string Decode(byte[] bytes, bool partial = false)
    {
        if (bytes is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        int length = bytes.Length;
        for (int back = 1; partial && back <= Math.Min(3, bytes.Length); back++)
        {
            byte b = bytes[^back];
            if ((b & 0xC0) == 0x80) continue; // lanjutan dari huruf yang sama
            if ((b >= 0xF0 ? 4 : b >= 0xE0 ? 3 : b >= 0xC0 ? 2 : 1) > back) length -= back;
            break;
        }
        try { return new UTF8Encoding(false, true).GetString(bytes, 0, length); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }

    /// <summary>Berkas tanpa ekstensi yang dikenal dianggap teks bila tidak memuat byte kosong.</summary>
    public static bool LooksText(ReadOnlySpan<byte> start) =>
        start is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] || start.Length > 0 && !start.Contains((byte)0) && Controls(start) <= start.Length / 50;

    private static int Controls(ReadOnlySpan<byte> bytes)
    {
        int count = 0;
        foreach (byte b in bytes) if (b < 32 && b is not (9 or 10 or 12 or 13 or 27)) count++;
        return count;
    }
}
