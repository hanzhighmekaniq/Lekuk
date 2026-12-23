using System.Text.Json;

namespace Lekuk.Core;

/// <summary>Bagian event Claude Code yang dipakai Lekuk. Prompt, kode, dan hasil alat sengaja tidak diambil.</summary>
public sealed record AiEvent(string Name, string SessionId)
{
    public string Project { get; init; } = "";
    public string? Tool { get; init; }
    public string? ToolUseId { get; init; }
    public string? TaskId { get; init; }
    public string? NotificationType { get; init; }
    public string? Error { get; init; }
    public bool FromSubagent { get; init; }
    public int BackgroundTasks { get; init; }

    /// <summary>Null bila isinya bukan event yang dikenali.</summary>
    public static AiEvent? Parse(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return null;
        if (Text("hook_event_name") is not { Length: > 0 } name || Text("session_id") is not { Length: > 0 } id) return null;
        return new(name, id)
        {
            Project = ProjectName(Text("cwd")),
            Tool = Text("tool_name"),
            ToolUseId = Text("tool_use_id"),
            TaskId = Text("task_id"),
            NotificationType = Text("notification_type"),
            // Pada PostToolUseFailure field ini berisi keluaran perintah, jadi hanya diambil dari StopFailure.
            Error = name == "StopFailure" ? Text("error") : null,
            FromSubagent = Text("agent_id") is not null,
            BackgroundTasks = json.TryGetProperty("background_tasks", out var tasks) && tasks.ValueKind == JsonValueKind.Array
                ? tasks.GetArrayLength() : 0,
        };

        string? Text(string key) =>
            json.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    private static string ProjectName(string? cwd)
    {
        string trimmed = (cwd ?? "").TrimEnd('/', '\\');
        return trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
    }
}
