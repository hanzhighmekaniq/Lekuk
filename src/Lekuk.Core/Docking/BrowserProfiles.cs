using System.Text.Json;

namespace Lekuk.Core.Docking;

/// <param name="Folder">Nama folder profil, dipakai pada --profile-directory.</param>
public sealed record BrowserProfile(string Name, string Folder);

/// <summary>Profil Chrome, Edge, dan peramban lain yang berbasis Chromium.</summary>
public static class BrowserProfiles
{
    /// <summary>Program peramban dan letak datanya di bawah folder data lokal.</summary>
    public static readonly (string Program, string Data)[] Known =
    [
        ("chrome.exe", @"Google\Chrome\User Data"), ("msedge.exe", @"Microsoft\Edge\User Data"), ("brave.exe", @"BraveSoftware\Brave-Browser\User Data"),
        ("vivaldi.exe", @"Vivaldi\User Data"), ("chromium.exe", @"Chromium\User Data"),
    ];

    /// <param name="json">Isi berkas "Local State".</param>
    public static BrowserProfile[] Read(string json)
    {
        try
        {
            using var data = JsonDocument.Parse(json);
            if (!data.RootElement.TryGetProperty("profile", out var profile) || !profile.TryGetProperty("info_cache", out var cache) || cache.ValueKind != JsonValueKind.Object) return [];
            return [.. cache.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object)
                .Select(p => new BrowserProfile(p.Value.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } text ? text : p.Name, p.Name))
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (JsonException) { return []; }
    }

    public static string Argument(BrowserProfile profile) => $"--profile-directory=\"{profile.Folder}\"";
}
