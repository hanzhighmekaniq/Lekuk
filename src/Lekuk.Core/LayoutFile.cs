using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lekuk.Core;

/// <summary>Berkas untuk memindahkan tampilan ke komputer lain. Data pribadi tidak pernah ikut.</summary>
public static class LayoutFile
{
    private const string Mark = "lekuk", Body = "pengaturan", Home = "%USERPROFILE%";

    /// <summary>Tidak pernah diekspor; saat impor, nilai yang sekarang dipertahankan.</summary>
    public static readonly string[] Personal =
    [
        nameof(AppSettings.Place), nameof(AppSettings.WeatherPlace), nameof(AppSettings.Calendars), nameof(AppSettings.CustomTimes), nameof(AppSettings.MusicWebUrl),
        nameof(AppSettings.ChatProvider), nameof(AppSettings.ChatModels), nameof(AppSettings.ChatInstructions), nameof(AppSettings.MutedApps), nameof(AppSettings.WindowsNotifications),
        nameof(AppSettings.CaptureFolder), nameof(AppSettings.PrayerSoundFile), nameof(AppSettings.WallpaperImage), nameof(AppSettings.WallpaperOn), nameof(AppSettings.DockIconFolder),
        nameof(AppSettings.StartImage), nameof(AppSettings.PrompterTitle), nameof(AppSettings.PrompterHint), nameof(AppSettings.NotchMonitor), nameof(AppSettings.LastPage),
        nameof(AppSettings.Language), nameof(AppSettings.HideOnFullscreen),
    ];

    /// <param name="profile">Folder pengguna; diganti tanda umum supaya nama akunnya tidak ikut tersimpan.</param>
    public static string Write(AppSettings settings, string profile)
    {
        var body = JsonSerializer.SerializeToNode(settings, JsonText.Options)!.AsObject();
        foreach (string name in Personal) body.Remove(name);
        // Isi widget seperti catatan dan folder foto hanya ada di komputer ini.
        foreach (var widget in body[nameof(AppSettings.Widgets)]!.AsArray().OfType<JsonObject>())
            foreach (string own in new[] { nameof(Widgets.Widget.Note), nameof(Widgets.Widget.Folder), nameof(Widgets.Widget.Monitor) }) widget.Remove(own);
        Texts(body, t => t.StartsWith(profile + '\\', StringComparison.OrdinalIgnoreCase) ? Home + t[profile.Length..] : t);
        return new JsonObject { [Mark] = 1, [Body] = body }.ToJsonString(JsonText.Options);
    }

    /// <param name="exists">Apakah berkas atau folder ini ada di komputer ini; pintasan ke yang tidak ada dibuang.</param>
    /// <returns>Pengaturan yang baru, atau null bila berkasnya bukan buatan Lekuk.</returns>
    public static AppSettings? Read(string json, AppSettings current, string profile, Func<string, bool> exists)
    {
        JsonObject? body;
        try { body = JsonNode.Parse(json) is JsonObject root && root[Mark] is JsonValue ? root[Body] as JsonObject : null; }
        catch (JsonException) { return null; }
        if (body is null) return null;

        Texts(body, t => t.StartsWith(Home + '\\', StringComparison.OrdinalIgnoreCase) ? profile + t[Home.Length..] : t);
        var next = current.Clone();
        foreach (var property in typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (Personal.Contains(property.Name) || !property.CanWrite || !body.TryGetPropertyValue(property.Name, out var value) || value is null) continue;
            // Pilihan dari versi lain yang belum dikenal dilewati, bukan menggagalkan seluruh berkas.
            try { if (value.Deserialize(property.PropertyType, JsonText.Options) is { } read) property.SetValue(next, read); }
            catch (JsonException) { }
        }
        next.Shortcuts = [.. (next.Shortcuts ?? []).Where(s => s?.Target is { } t && Present(t))];
        next.DockItems = Usable(next.DockItems);
        next.StartPins = Usable(next.StartPins);
        next.Widgets = [.. (next.Widgets ?? []).Where(w => w is not null).Select(w => w with { Items = [.. (w.Items ?? []).Where(i => i?.Target is { } t && Present(t))] })];
        (next.DockSeeded, next.StartSeeded) = (true, true);
        return next.Normalize();

        bool Present(string target) => !Path.IsPathFullyQualified(target) || exists(target);
        Docking.DockItem[] Usable(Docking.DockItem[]? items) => [.. (items ?? []).Where(i => i is not null && Present(i.Target ?? "")).Select(i => i with { Items = [.. (i.Items ?? []).Where(x => x is not null && Present(x.Target ?? ""))], Icon = i.Icon is { Length: > 0 } icon && Present(icon) ? icon : "" })];
    }

    private static void Texts(JsonNode? node, Func<string, string> change)
    {
        if (node is JsonObject map)
        {
            foreach (var (key, value) in map.ToList())
                if (value is JsonValue v && v.TryGetValue(out string? text)) { if (change(text) is var next && next != text) map[key] = next; }
                else Texts(value, change);
        }
        else if (node is JsonArray list)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i] is JsonValue v && v.TryGetValue(out string? text)) { if (change(text) is var next && next != text) list[i] = next; }
                else Texts(list[i], change);
        }
    }
}
