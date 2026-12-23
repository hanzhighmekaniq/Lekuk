using System.Text.Json;
using Lekuk.Core;

namespace Lekuk.Tests;

public class AiSessionsTests
{
    private readonly AiSessions _all = new();
    private DateTimeOffset _now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    private AiSession? Send(string name, double afterSeconds = 5, string session = "a", string? tool = null, string? id = null,
        string? task = null, string? notification = null, bool sub = false, int background = 0, string? error = null)
    {
        _now += TimeSpan.FromSeconds(afterSeconds);
        return _all.Apply(new(name, session)
        {
            Project = "Toko", Tool = tool, ToolUseId = id, TaskId = task, NotificationType = notification,
            FromSubagent = sub, BackgroundTasks = background, Error = error,
        }, _now);
    }

    private AiSession Only => Assert.Single(_all.Ordered());

    [Fact]
    public void Normal_turn()
    {
        Send("SessionStart");
        Assert.Equal(AiState.Ready, Only.State);
        Assert.Equal(AiState.Working, Send("UserPromptSubmit")!.State);
        Send("PreToolUse", tool: "Bash", id: "1");
        Assert.Equal("Menjalankan perintah", AiText.Detail(Only, _now));
        Send("PostToolUse", tool: "Bash", id: "1");
        Assert.Equal("Berpikir", AiText.Detail(Only, _now));
        Assert.Equal(AiState.Done, Send("Stop", background: 1)!.State);
        Assert.Equal("Selesai, 1 tugas latar berjalan", AiText.Detail(Only, _now));
        Send("SessionEnd");
        Assert.Empty(_all.Ordered());
    }

    [Fact]
    public void Late_PreToolUse_does_not_hide_permission_request()
    {
        Send("UserPromptSubmit");
        Send("PermissionRequest", tool: "Bash");
        Send("PreToolUse", 0.05, tool: "Bash", id: "1");
        Assert.Equal(AiState.NeedsPermission, Only.State);
        Send("PostToolUse", tool: "Bash", id: "1");
        Assert.Equal(AiState.Working, Only.State);
    }

    [Fact]
    public void Parallel_tool_finishing_keeps_permission_request()
    {
        Send("UserPromptSubmit");
        Send("PermissionRequest", tool: "Bash");
        Send("PostToolUse", tool: "Read", id: "2");
        Assert.Equal(AiState.NeedsPermission, Only.State);
    }

    [Fact]
    public void PreToolUse_arriving_after_its_result_is_ignored()
    {
        Send("UserPromptSubmit");
        Send("PostToolUse", tool: "Read", id: "1");
        Send("PreToolUse", 0.05, tool: "Read", id: "1");
        Assert.Null(Only.Tool);
    }

    [Theory]
    [InlineData("Stop", AiState.Done)]
    [InlineData("StopFailure", AiState.Failed)]
    [InlineData("Interrupt", AiState.Stopped)]
    public void Finished_turn_is_not_revived_by_stragglers(string end, AiState expected)
    {
        Send("UserPromptSubmit");
        Send(end);
        Send("PostToolUse", 0.1, tool: "Read", id: "1");
        Send("PreToolUse", 60, tool: "Read", id: "2", sub: true);
        Assert.Equal(expected, Only.State);
        Send("UserPromptSubmit");
        Assert.Equal(AiState.Working, Only.State);
    }

    [Fact]
    public void Event_after_session_end_does_not_bring_it_back()
    {
        Send("UserPromptSubmit");
        Send("SessionEnd");
        Send("Stop", 0.1);
        Assert.Empty(_all.Ordered());
        Send("SessionStart", 0.1);
        Assert.Single(_all.Ordered());
    }

    [Fact]
    public void Idle_notice_ends_a_turn_whose_stop_was_missed()
    {
        Send("UserPromptSubmit");
        Assert.Equal(AiState.Done, Send("Notification", notification: "idle_prompt")!.State);
        Send("UserPromptSubmit");
        Send("Notification", notification: "permission_prompt");
        Send("Notification", notification: "idle_prompt");
        Assert.Equal(AiState.NeedsPermission, Only.State); // izinnya masih ditunggu
        Send("Stop");
        Send("Notification", notification: "idle_prompt");
        Assert.Equal(AiState.Done, Only.State);
    }

    [Fact]
    public void Question_needs_reply() =>
        Assert.Equal(AiState.NeedsReply, Send("PreToolUse", tool: "AskUserQuestion", id: "1")!.State);

    [Fact]
    public void Task_progress_resets_after_all_done()
    {
        Send("UserPromptSubmit");
        Send("TaskCreated", task: "1");
        Send("TaskCreated", task: "2");
        Send("TaskCompleted", task: "1");
        Assert.Equal((1, 2), (Only.TasksDone, Only.TasksTotal));
        Send("UserPromptSubmit");
        Assert.Equal(2, Only.TasksTotal);
        Send("TaskCompleted", task: "2");
        Send("UserPromptSubmit");
        Assert.Equal(0, Only.TasksTotal);
    }

    [Fact]
    public void Sessions_needing_attention_come_first()
    {
        Send("PermissionRequest", session: "izin", tool: "Bash");
        Send("UserPromptSubmit", session: "kerja");
        Send("UserPromptSubmit", session: "usai");
        Send("Stop", session: "usai");
        Assert.Equal(["izin", "kerja", "usai"], _all.Ordered().Select(s => s.Id));
    }

    [Fact]
    public void Silent_session_is_labelled_then_forgotten()
    {
        Send("UserPromptSubmit");
        Assert.Equal("Tidak ada kabar", AiText.Short(Only, _now.AddMinutes(31)));
        _all.Forget(_now.AddHours(13));
        Assert.Empty(_all.Ordered());
    }

    [Fact]
    public void Parse_keeps_only_needed_fields()
    {
        var e = AiEvent.Parse(JsonDocument.Parse("""
            {"hook_event_name":"PostToolUseFailure","session_id":"s","cwd":"C:\\Kerja\\Toko Saya\\","tool_name":"Bash",
             "tool_use_id":"t","error":"RAHASIA","tool_input":{"command":"RAHASIA"},"prompt":"RAHASIA"}
            """).RootElement)!;
        Assert.Equal(("Toko Saya", "Bash", "t"), (e.Project, e.Tool, e.ToolUseId));
        Assert.DoesNotContain("RAHASIA", e.ToString());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"hook_event_name":"Stop"}""")]
    [InlineData("""{"hook_event_name":5,"session_id":"s"}""")]
    public void Parse_rejects_unknown_shapes(string json) => Assert.Null(AiEvent.Parse(JsonDocument.Parse(json).RootElement));
}
