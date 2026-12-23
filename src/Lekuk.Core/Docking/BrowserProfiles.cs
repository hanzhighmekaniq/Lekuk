using System.Text.Json;

namespace Lekuk.Core.Docking;

/// <param name="Argument">Perintah untuk membuka peramban dengan profil ini.</param>
public sealed record BrowserProfile(string Name, string Argument);

/// <summary>Profil Chrome, Edge, dan peramban lain berbasis Chromium, serta Firefox dan turunannya.</summary>
public static class BrowserProfiles
{
    /// <summary>Program peramban dan berkas daftar profilnya.</summary>
    public static readonly (string Program, Environment.SpecialFolder Root, string File)[] Known =
    [
        ("chrome.exe", Environment.SpecialFolder.LocalApplicationData, @"Google\Chrome\User Data\Local State"),
        ("msedge.exe", Environment.SpecialFolder.LocalApplicationData, @"Microsoft\Edge\User Data\Local State"),
        ("brave.exe", Environment.SpecialFolder.LocalApplicationData, @"BraveSoftware\Brave-Browser\User Data\Local State"),
        ("vivaldi.exe", Environment.SpecialFolder.LocalApplicationData, @"Vivaldi\User Data\Local State"),
        ("chromium.exe", Environment.SpecialFolder.LocalApplicationData, @"Chromium\User Data\Local State"),
        ("firefox.exe", Environment.SpecialFolder.ApplicationData, @"Mozilla\Firefox\profiles.ini"),
        ("zen.exe", Environment.SpecialFolder.ApplicationData, @"zen\profiles.ini"),
        ("librewolf.exe", Environment.SpecialFolder.ApplicationData, @"librewolf\profiles.ini"),
    ];

    public static BrowserProfile[] Read(string text) =>
        [.. (text.TrimStart().StartsWith('{') ? Chromium(text) : Firefox(text)).Where(p => !p.Name.Contains('"')).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Firefox selalu membuat profil lama yang kosong di samping profil yang dipakai.</summary>
    private const string Leftover = "default";

    private static BrowserProfile[] Chromium(string json)
    {
        try
        {
            using var data = JsonDocument.Parse(json);
            if (!data.RootElement.TryGetProperty("profile", out var profile) || !profile.TryGetProperty("info_cache", out var cache) || cache.ValueKind != JsonValueKind.Object) return [];
            return [.. cache.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object)
                .Select(p => new BrowserProfile(p.Value.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } text ? text : p.Name, $"--profile-directory=\"{p.Name}\""))];
        }
        catch (JsonException) { return []; }
    }

    // Bagian [Profile0], [Profile1], dan seterusnya; bagian lain seperti [Install…] bukan profil.
    private static IEnumerable<BrowserProfile> Firefox(string ini)
    {
        var all = Sections(ini).ToList();
        return all.Count > 1 && all.Any(p => p.Name.StartsWith(Leftover + "-", StringComparison.Ordinal)) ? all.Where(p => p.Name != Leftover) : all;
    }

    private static IEnumerable<BrowserProfile> Sections(string ini)
    {
        bool inside = false;
        foreach (string line in ini.Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith('[')) inside = line.StartsWith("[Profile", StringComparison.OrdinalIgnoreCase);
            else if (inside && line.StartsWith("Name=", StringComparison.OrdinalIgnoreCase) && line[5..] is { Length: > 0 } name) yield return new(name, $"-P \"{name}\"");
        }
    }
}
