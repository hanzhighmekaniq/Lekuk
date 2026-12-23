using System.Text.Json;

namespace Lekuk.Core.Docking;

/// <param name="Id">AppUserModelID; kosong bila disematkan sebagai pintasan.</param>
/// <param name="Link">Berkas .lnk, bisa memuat variabel seperti %ALLUSERSPROFILE%.</param>
public sealed record StartPin(string Id, string Link);

/// <summary>Susunan Menu Mulai Windows 11 dalam bentuk JSON dari perintah Export-StartLayout.</summary>
public static class StartLayout
{
    public static StartPin[] Read(string json)
    {
        try
        {
            using var data = JsonDocument.Parse(json.TrimStart('\uFEFF'));
            if (!data.RootElement.TryGetProperty("pinnedList", out var list) || list.ValueKind != JsonValueKind.Array) return [];
            return [.. list.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object).Select(p => new StartPin(Text(p, "packagedAppId") + Text(p, "desktopAppId"), Text(p, "desktopAppLink"))).Where(p => p.Id.Length + p.Link.Length > 0)];
        }
        catch (JsonException) { return []; }

        static string Text(JsonElement pin, string name) => pin.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
    }

    /// <summary>Pencopot dan bantuan tidak ikut di daftar semua aplikasi, tetapi tetap bisa dicari.</summary>
    public static bool IsNoise(string name)
    {
        string[] words = ["uninstall", "copot", "readme", "release notes", "documentation", "website", "manual", "help"];
        return words.Any(w => name.StartsWith(w + " ", StringComparison.OrdinalIgnoreCase) || name.Equals(w, StringComparison.OrdinalIgnoreCase) || name.EndsWith(" " + w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Huruf untuk pengelompokan; angka dan simbol menjadi satu kelompok.</summary>
    public static string Letter(string name)
    {
        string first = name.Trim();
        if (first.Length == 0 || !char.IsLetter(first[0])) return "#";
        // É dan E masuk ke huruf yang sama.
        char plain = first[..1].Normalize(System.Text.NormalizationForm.FormD)[0];
        return char.ToUpperInvariant(plain).ToString();
    }
}
