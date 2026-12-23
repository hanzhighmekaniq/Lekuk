namespace Lekuk.Core;

public enum AiState { Ready, Working, NeedsPermission, NeedsReply, Done, Failed, Stopped }

public sealed class AiSession(string id)
{
    internal readonly HashSet<string> CreatedTasks = [], CompletedTasks = [], FinishedTools = [];

    public string Id { get; } = id;
    public string Project { get; internal set; } = "";
    public AiState State { get; internal set; }
    public string? Tool { get; internal set; }
    internal string? ToolUseId { get; set; }
    public string? Error { get; internal set; }
    public int BackgroundTasks { get; internal set; }
    public DateTimeOffset TurnStarted { get; internal set; }
    public DateTimeOffset StateSince { get; internal set; }
    public DateTimeOffset LastEvent { get; internal set; }

    public int TasksDone => CompletedTasks.Count;
    public int TasksTotal => CreatedTasks.Union(CompletedTasks).Count();
    public bool NeedsAttention => State is AiState.NeedsPermission or AiState.NeedsReply;
}

/// <summary>
/// Mengubah event hook menjadi status per sesi. Event dikirim di latar belakang,
/// jadi urutan tibanya bisa sedikit tertukar dan harus ditoleransi.
/// </summary>
public sealed class AiSessions
{
    private static readonly TimeSpan Reorder = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan QuietAfter = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan ForgetAfter = TimeSpan.FromHours(12);

    private readonly Dictionary<string, AiSession> _sessions = [];
    private readonly Dictionary<string, DateTimeOffset> _ended = [];

    /// <summary>Yang butuh perhatian lebih dulu, lalu yang bekerja, lalu yang terbaru.</summary>
    public IReadOnlyList<AiSession> Ordered() =>
        [.. _sessions.Values
            .OrderBy(s => s.NeedsAttention ? 0 : s.State == AiState.Working ? 1 : 2)
            .ThenByDescending(s => s.LastEvent)];

    /// <returns>Sesi yang statusnya berubah, atau null.</returns>
    public AiSession? Apply(AiEvent e, DateTimeOffset now)
    {
        if (e.Name == "SessionEnd")
        {
            _sessions.Remove(e.SessionId);
            _ended[e.SessionId] = now;
            return null;
        }
        if (_ended.TryGetValue(e.SessionId, out var ended))
        {
            if (e.Name is not ("SessionStart" or "UserPromptSubmit") && now - ended < TimeSpan.FromSeconds(5)) return null;
            _ended.Remove(e.SessionId);
        }

        if (!_sessions.TryGetValue(e.SessionId, out var s))
            _sessions[e.SessionId] = s = new(e.SessionId) { TurnStarted = now, StateSince = now };
        s.LastEvent = now;
        if (e.Project.Length > 0 && !e.FromSubagent) s.Project = e.Project;

        var before = s.State;
        Transition(s, e, now);
        if (s.State == before) return null;
        s.StateSince = now;
        return s;
    }

    public void Forget(DateTimeOffset now)
    {
        foreach (var s in _sessions.Values.Where(s => now - s.LastEvent > ForgetAfter).ToList()) _sessions.Remove(s.Id);
        foreach (var (id, at) in _ended.Where(p => now - p.Value > TimeSpan.FromMinutes(1)).ToList()) _ended.Remove(id);
    }

    private static void Transition(AiSession s, AiEvent e, DateTimeOffset now)
    {
        switch (e.Name)
        {
            case "UserPromptSubmit":
                if (s.TasksTotal > 0 && s.TasksDone >= s.TasksTotal) { s.CreatedTasks.Clear(); s.CompletedTasks.Clear(); }
                s.FinishedTools.Clear();
                s.TurnStarted = now;
                SetTool(s, null, null);
                s.Error = null;
                s.BackgroundTasks = 0;
                s.State = AiState.Working;
                break;

            case "PreToolUse":
                if (IgnoreToolEvent(s, e, now) || (e.ToolUseId is not null && s.FinishedTools.Contains(e.ToolUseId))) break;
                if (AsksUser(e.Tool)) { SetTool(s, e.Tool, e.ToolUseId); s.State = AiState.NeedsReply; break; }
                // PreToolUse dari permintaan izin yang sama bisa tiba belakangan.
                if (s.NeedsAttention && now - s.StateSince < Reorder) break;
                SetTool(s, e.Tool, e.ToolUseId);
                s.State = AiState.Working;
                break;

            case "PostToolUse" or "PostToolUseFailure":
                if (e.ToolUseId is not null) s.FinishedTools.Add(e.ToolUseId);
                if (IgnoreToolEvent(s, e, now)) break;
                // Alat lain yang berjalan paralel selesai; izin yang ditunggu belum dijawab.
                if (s.NeedsAttention && e.Tool != s.Tool) break;
                if (s.NeedsAttention || s.ToolUseId == e.ToolUseId) SetTool(s, null, null);
                s.State = AiState.Working;
                break;

            case "PermissionRequest":
                SetTool(s, e.Tool, null);
                s.State = AsksUser(e.Tool) ? AiState.NeedsReply : AiState.NeedsPermission;
                break;

            case "PermissionDenied":
                if (!IgnoreToolEvent(s, e, now)) { SetTool(s, null, null); s.State = AiState.Working; }
                break;

            case "Notification":
                if (e.NotificationType == "permission_prompt" && !s.NeedsAttention) s.State = AiState.NeedsPermission;
                else if (e.NotificationType is "elicitation_dialog" or "elicitation_url_dialog") s.State = AiState.NeedsReply;
                // Claude sudah lama menunggu pengguna, jadi event berhentinya terlewat, misalnya karena Lekuk baru dibuka.
                else if (e.NotificationType == "idle_prompt" && s.State == AiState.Working) End(AiState.Done);
                break;

            case "TaskCreated" when e.TaskId is not null: s.CreatedTasks.Add(e.TaskId); break;
            case "TaskCompleted" when e.TaskId is not null: s.CompletedTasks.Add(e.TaskId); break;

            case "Stop": End(AiState.Done); s.BackgroundTasks = e.BackgroundTasks; break;
            case "StopFailure": End(AiState.Failed); s.Error = e.Error; break;
            case "Interrupt": End(AiState.Stopped); break;
        }

        void End(AiState state) { SetTool(s, null, null); s.State = state; }
    }

    // Setelah giliran berakhir, event alat yang terlambat atau milik subagen latar tidak menghidupkannya lagi.
    private static bool IgnoreToolEvent(AiSession s, AiEvent e, DateTimeOffset now) =>
        s.State is AiState.Done or AiState.Failed or AiState.Stopped && (e.FromSubagent || now - s.StateSince < Reorder);

    private static bool AsksUser(string? tool) => tool is "AskUserQuestion" or "ExitPlanMode";

    private static void SetTool(AiSession s, string? tool, string? id) => (s.Tool, s.ToolUseId) = (tool, id);
}
