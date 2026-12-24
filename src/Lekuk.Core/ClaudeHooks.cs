using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lekuk.Core;

/// <summary>Menambah dan melepas hook Lekuk di settings.json Claude Code tanpa menyentuh isi lainnya.</summary>
public static class ClaudeHooks
{
    public const int Port = 47615;
    public const string Path = "/lekuk/claude";
    public static readonly string Url = $"http://127.0.0.1:{Port}{Path}";

    public static readonly string[] Events =
    [
        "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure", "PermissionRequest",
        "PermissionDenied", "Notification", "TaskCreated", "TaskCompleted", "Stop", "StopFailure", "Interrupt", "SessionEnd",
    ];

    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <exception cref="FormatException">Isi tidak bisa dibaca dengan aman; jangan ditimpa.</exception>
    public static string Install(string? json, string curl, string headerFile)
    {
        var root = Read(json);
        RemoveFrom(root);
        if (root["hooks"] is null) root["hooks"] = new JsonObject();
        var hooks = root["hooks"]!.AsObject();
        foreach (string name in Events)
        {
            if (hooks[name] is null) hooks[name] = new JsonArray();
            hooks[name]!.AsArray().Add(new JsonObject { ["hooks"] = new JsonArray(Handler(curl, headerFile)) });
        }
        return root.ToJsonString(Format);
    }

    public static string Remove(string? json)
    {
        var root = Read(json);
        RemoveFrom(root);
        return root.ToJsonString(Format);
    }

    public static bool IsInstalled(string? json)
    {
        try
        {
            return Read(json)["hooks"] is JsonObject hooks
                && Events.All(e => hooks[e] is JsonArray groups && groups.Any(g => Handlers(g).Any(IsOurs)));
        }
        catch (FormatException) { return false; }
    }

    private static JsonObject Handler(string curl, string headerFile)
    {
        return new JsonObject
        {
            ["type"] = "command",
            ["command"] = curl,
            ["args"] = new JsonArray("-q", "-s", "-m", "1", "--noproxy", "*", "-o", "NUL", "-H", "@" + headerFile,
                "-H", "Content-Type: application/json", "-H", "Expect:", "--data-binary", "@-", Url),
            // Di latar belakang: tidak menunda Claude Code, dan tidak menampilkan galat saat Lekuk ditutup.
            ["async"] = true,
            ["timeout"] = 2,
        };
    }

    private static JsonObject Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var root = JsonNode.Parse(json) as JsonObject ?? throw new FormatException(T("Isi settings.json bukan objek JSON."));
            _ = root.Count; // memaksa pemeriksaan kunci ganda
            if (root["hooks"] is { } hooks)
            {
                if (hooks is not JsonObject map) throw new FormatException(T("Bagian hooks di settings.json tidak dikenali."));
                if (map.Any(p => p.Value is not JsonArray)) throw new FormatException(T("Bagian hooks di settings.json tidak dikenali."));
            }
            return root;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new FormatException(T("settings.json tidak bisa dibaca."), ex);
        }
    }

    private static void RemoveFrom(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks) return;
        bool removedAny = false;
        foreach (string name in hooks.Select(p => p.Key).ToList())
        {
            bool removed = false;
            var groups = hooks[name]!.AsArray();
            foreach (var group in groups.ToList())
            {
                var ours = Handlers(group).Where(IsOurs).ToList();
                if (ours.Count == 0) continue;
                removed = removedAny = true;
                var list = group!["hooks"]!.AsArray();
                foreach (var handler in ours) list.Remove(handler);
                if (list.Count == 0) groups.Remove(group);
            }
            if (removed && groups.Count == 0) hooks.Remove(name);
        }
        if (removedAny && hooks.Count == 0) root.Remove("hooks");
    }

    private static IEnumerable<JsonNode?> Handlers(JsonNode? group) =>
        group is JsonObject g && g["hooks"] is JsonArray list ? list : [];

    private static bool IsOurs(JsonNode? handler) =>
        handler is JsonObject h && h["args"] is JsonArray args
        && args.Any(a => a is JsonValue v && v.TryGetValue(out string? text) && text == Url);
}
