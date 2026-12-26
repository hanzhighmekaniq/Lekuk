using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lekuk.Core.Docking;
using Lekuk.Core.Widgets;

namespace Lekuk.Core;

public enum LayoutCodeProblem { None, Missing, Broken, Newer }

/// <summary>Setelan sebagai satu baris teks untuk dikirim lewat obrolan. Hanya yang berbeda dari bawaan yang ditulis, supaya pendek.</summary>
/// <remarks>
/// Kode datang dari orang lain, jadi tidak pernah dipercaya untuk menunjuk program, perintah, atau berkas: aplikasi hanya dikenali
/// lewat daftar aplikasi di komputer penerima, dan namanya diambil dari daftar itu juga.
/// </remarks>
public static partial class LayoutCode
{
    private const string Name = "HANZDECK";
    private const int Version = 1, LongestText = 200_000, LongestBody = 1_000_000, CheckLength = 4;
    private static readonly JsonSerializerOptions Compact = new(JsonText.Options) { WriteIndented = false };

    /// <summary>Tetap milik penerima, selain <see cref="LayoutFile.Personal"/>: pilihan soal privasi, letak di layarnya, wallpaper, dan catatan dalam.</summary>
    private static readonly string[] Own =
    [
        nameof(AppSettings.LyricsOnline), nameof(AppSettings.ClipboardEnabled), nameof(AppSettings.ClipboardImages), nameof(AppSettings.NotificationPreview), nameof(AppSettings.QuietMode),
        nameof(AppSettings.FloatingLyricsX), nameof(AppSettings.FloatingLyricsY),
        nameof(AppSettings.WallpaperKind), nameof(AppSettings.WallpaperPalette), nameof(AppSettings.WallpaperSeed), nameof(AppSettings.WallpaperGrain), nameof(AppSettings.WallpaperRotation),
        nameof(AppSettings.WallpaperAllScreens), nameof(AppSettings.WallpaperTile), nameof(AppSettings.WallpaperWhole),
        nameof(AppSettings.KnownPages), nameof(AppSettings.KnownModules), nameof(AppSettings.DockSeeded), nameof(AppSettings.StartSeeded),
    ];

    private static bool Shared(string name) => !LayoutFile.Personal.Contains(name) && !Own.Contains(name);

    // Pintasan bawaan aman dipakai di komputer mana pun.
    private static readonly ShortcutItem[] Usual = new AppSettings().Shortcuts;

    public static string Write(AppSettings settings)
    {
        var clean = settings.Clone();
        clean.DockItems = Portable(clean.DockItems);
        clean.StartPins = Portable(clean.StartPins);
        clean.Shortcuts = Portable(clean.Shortcuts);
        clean.Widgets = [.. clean.Widgets.Select(w => Bare(w, Portable(w.Items)))];

        JsonObject body = Body(clean), usual = Body(new AppSettings().Normalize());
        foreach (string name in body.Select(p => p.Key).ToList())
            if (!Shared(name) || JsonNode.DeepEquals(body[name], usual[name])) body.Remove(name);

        using var packed = new MemoryStream();
        using (var brotli = new BrotliStream(packed, CompressionLevel.SmallestSize, true)) brotli.Write(JsonSerializer.SerializeToUtf8Bytes(body, Compact));
        byte[] data = packed.ToArray();
        return $"{Name}{Version}#{Convert.ToBase64String([.. Check(data), .. data]).TrimEnd('=')}#";
    }

    /// <param name="text">Boleh seluruh pesannya; kodenya dicari sendiri.</param>
    /// <param name="apps">Aplikasi di komputer ini: alamat shell dan namanya.</param>
    public static LayoutCodeProblem Read(string? text, AppSettings current, IReadOnlyDictionary<string, string> apps, out AppSettings? next)
    {
        next = null;
        if (text is null || Start().Match(text) is not { Success: true } start) return LayoutCodeProblem.Missing;
        if (start.Groups[1].Value != Version.ToString(CultureInfo.InvariantCulture)) return LayoutCodeProblem.Newer;
        if (Unpack(text.AsSpan(start.Index + start.Length)) is not { } body) return LayoutCodeProblem.Broken;

        // Yang tidak tertulis di kode berarti bawaan, bukan pilihan penerima sebelumnya.
        var made = new AppSettings();
        foreach (var property in typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            if (property.CanWrite && !Shared(property.Name)) property.SetValue(made, property.GetValue(current));
        JsonText.Fill(made, body, Shared);

        made.DockItems = Join(Local(made.DockItems, apps), current.DockItems);
        made.StartPins = Join(Local(made.StartPins, apps), current.StartPins);
        var shortcuts = Local(made.Shortcuts, apps);
        made.Shortcuts = [.. shortcuts, .. current.Shortcuts.Where(mine => shortcuts.All(s => !Same(s.Target, mine.Target)))];
        Widget[] widgets = [.. (made.Widgets ?? []).Where(w => w is not null).Select(w => Bare(w, Local(w.Items, apps)))];
        made.Widgets = widgets.Length > 0 ? widgets : current.Widgets; // pengirim tanpa widget tidak menghapus widget penerima
        if (made.StartLogo == StartLogo.Image && string.IsNullOrEmpty(made.StartImage)) made.StartLogo = StartLogo.Lekuk;
        made.DockSeeded = true;
        made.StartSeeded |= made.StartPins.Length > 0;
        next = made.Normalize();
        return LayoutCodeProblem.None;
    }

    private static JsonObject Body(AppSettings settings) => JsonSerializer.SerializeToNode(settings, Compact)!.AsObject();
    private static byte[] Check(byte[] data) => SHA256.HashData(data)[..CheckLength];
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static JsonObject? Unpack(ReadOnlySpan<char> text)
    {
        var letters = new System.Text.StringBuilder();
        bool ended = false;
        foreach (char c in text)
        {
            if (c == '#') { ended = true; break; }
            // Aplikasi obrolan dan email bisa menyisipkan baris baru atau tanda yang tidak terlihat.
            if (char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format) continue;
            if (letters.Length >= LongestText) return null;
            letters.Append(c);
        }
        if (!ended) return null; // terpotong saat disalin
        letters.Append('=', (4 - letters.Length % 4) % 4);
        var bytes = new byte[letters.Length];
        if (!Convert.TryFromBase64String(letters.ToString(), bytes, out int length) || length <= CheckLength) return null;
        byte[] data = bytes[CheckLength..length];
        if (!Check(data).AsSpan().SequenceEqual(bytes.AsSpan(0, CheckLength))) return null;
        try
        {
            using var brotli = new BrotliStream(new MemoryStream(data), CompressionMode.Decompress);
            var plain = new byte[LongestBody + 1];
            int size = brotli.ReadAtLeast(plain, plain.Length, false);
            return size <= LongestBody ? JsonNode.Parse(plain.AsSpan(0, size)) as JsonObject : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException or InvalidDataException) { return null; }
    }

    // Catatan, folder, kota, dan monitor hanya berarti di komputer pemiliknya.
    private static Widget Bare(Widget w, ShortcutItem[] items) => w with { Note = 0, Folder = "", Monitor = "", Cities = [], Items = items };

    private static bool IsApp(string? target) => target?.StartsWith(AppMatch.Folder, StringComparison.OrdinalIgnoreCase) == true;

    private static DockItem[] Portable(DockItem[] items) =>
        [.. items.Where(i => i.Kind != DockKind.App || IsApp(i.Target) && i.Arguments.Length == 0).Select(i => i.Kind switch
        {
            DockKind.App => new DockItem(DockKind.App, "", i.Target),
            DockKind.Group => new DockItem(DockKind.Group, i.Name) { Items = Portable(i.Items) },
            _ => new DockItem(i.Kind),
        })];

    private static ShortcutItem[] Portable(ShortcutItem[] items) =>
        [.. items.Where(i => IsApp(i.Target) || Usual.Any(u => Same(u.Target, i.Target))).Select(i => IsApp(i.Target) ? new ShortcutItem("", i.Target) : Usual.First(u => Same(u.Target, i.Target)))];

    private static DockItem[] Local(DockItem[]? items, IReadOnlyDictionary<string, string> apps) =>
        [.. (items ?? []).Where(i => i is not null).Select(i => i.Kind switch
        {
            DockKind.App => apps.TryGetValue(i.Target ?? "", out string? name) ? new DockItem(DockKind.App, name, i.Target!) : null,
            DockKind.Group => Local(i.Items, apps).Where(x => x.Kind == DockKind.App).ToArray() is { Length: > 0 } inside ? new DockItem(DockKind.Group, i.Name ?? "") { Items = inside } : null,
            _ => new DockItem(i.Kind),
        }).OfType<DockItem>()];

    private static ShortcutItem[] Local(ShortcutItem[]? items, IReadOnlyDictionary<string, string> apps) =>
        [.. (items ?? []).Where(i => i is not null).Select(i => Usual.FirstOrDefault(u => Same(u.Target, i.Target)) ?? (apps.TryGetValue(i.Target ?? "", out string? name) ? new ShortcutItem(name, i.Target!) : null)).OfType<ShortcutItem>()];

    /// <summary>Susunan dari kode lebih dulu; aplikasi penerima yang belum ada di sana menyusul setelah aplikasi terakhir.</summary>
    private static DockItem[] Join(DockItem[] shared, DockItem[] mine)
    {
        var known = shared.SelectMany(i => i.Items.Append(i)).Where(i => i.Kind == DockKind.App).Select(i => i.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rest = mine.Where(i => i.Kind == DockKind.App ? i.Arguments.Length > 0 || !known.Contains(i.Target) : i.Kind == DockKind.Group && i.Items.Any(x => !known.Contains(x.Target)));
        int last = Array.FindLastIndex(shared, i => i.Kind is DockKind.App or DockKind.Group or DockKind.Start or DockKind.Search) + 1;
        return [.. shared[..last], .. rest, .. shared[last..]];
    }

    [GeneratedRegex(Name + @"(\d{1,4})#", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Start();
}
