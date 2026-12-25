using System.Security.Cryptography;
using System.Text.Json;

namespace Lekuk.Core;

/// <summary>Versi HanzDeck yang sudah dirilis di GitHub.</summary>
/// <param name="Setup">Alamat unduhan pemasangnya.</param>
/// <param name="Sha256">Sidik berkasnya menurut GitHub, huruf besar tanpa pemisah.</param>
public sealed record Release(Version Version, string Setup, long Size, string Sha256)
{
    private const string Repository = "hanzhighmekaniq/Lekuk";
    public const string Latest = $"https://api.github.com/repos/{Repository}/releases/latest";
    /// <summary>Halaman unduhan untuk dibuka di peramban.</summary>
    public const string Page = $"https://github.com/{Repository}/releases/latest";

    /// <returns>Null bila bukan rilis yang bisa dipasang: masih draf, tanpa pemasang, atau tanpa sidik yang bisa dicocokkan.</returns>
    /// <exception cref="JsonException">Bukan jawaban dari GitHub.</exception>
    public static Release? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || Flag(root, "draft") || Flag(root, "prerelease")) return null;
        if (!Version.TryParse(Text(root, "tag_name").TrimStart('v'), out var version) || version.Build < 0) return null;
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (Text(asset, "name") != $"HanzDeck-{version}-setup.exe") continue;
            string url = Text(asset, "browser_download_url"), digest = Text(asset, "digest");
            if (!url.StartsWith("https://github.com/", StringComparison.Ordinal) || !digest.StartsWith("sha256:", StringComparison.Ordinal) || digest.Length != 7 + 64) return null;
            return asset.TryGetProperty("size", out var size) && size.TryGetInt64(out long bytes) && bytes > 0 ? new(version, url, bytes, digest[7..].ToUpperInvariant()) : null;
        }
        return null;
    }

    /// <summary>Hanya berkas yang persis sama dengan yang dirilis yang boleh dijalankan.</summary>
    public bool Matches(Stream file)
    {
        file.Position = 0;
        return file.Length == Size && Convert.ToHexString(SHA256.HashData(file)) == Sha256;
    }

    private static string Text(JsonElement at, string name) => at.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
    private static bool Flag(JsonElement at, string name) => at.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
