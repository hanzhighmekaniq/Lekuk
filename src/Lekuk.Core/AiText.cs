namespace Lekuk.Core;

public static class AiText
{
    public static string Short(AiSession s, DateTimeOffset now) => s.State switch
    {
        AiState.Working when IsQuiet(s, now) => "Tidak ada kabar",
        AiState.Working => "Bekerja",
        AiState.NeedsPermission => "Perlu izin",
        AiState.NeedsReply => "Perlu jawaban",
        AiState.Done => "Selesai",
        AiState.Failed => "Gagal",
        AiState.Stopped => "Dihentikan",
        _ => "Siap",
    };

    public static string Detail(AiSession s, DateTimeOffset now) => s.State switch
    {
        AiState.Working when IsQuiet(s, now) => "Tidak ada kabar lebih dari 30 menit",
        AiState.Working => s.Tool is null ? "Berpikir" : ToolLabel(s.Tool),
        AiState.NeedsPermission => s.Tool is null ? "Perlu izin" : $"Perlu izin: {ToolLabel(s.Tool).ToLowerInvariant()}",
        AiState.NeedsReply => "Menunggu jawabanmu",
        AiState.Done when s.BackgroundTasks > 0 => $"Selesai, {s.BackgroundTasks} tugas latar berjalan",
        AiState.Failed => ErrorLabel(s.Error),
        _ => Short(s, now),
    };

    public static string Elapsed(TimeSpan time) => time.TotalMinutes < 1 ? $"{Math.Max(0, (int)time.TotalSeconds)} dtk"
        : time.TotalHours < 1 ? $"{(int)time.TotalMinutes} mnt"
        : $"{(int)time.TotalHours} jam {time.Minutes} mnt";

    private static bool IsQuiet(AiSession s, DateTimeOffset now) => now - s.LastEvent > AiSessions.QuietAfter;

    private static string ToolLabel(string tool) => tool switch
    {
        "Bash" or "PowerShell" => "Menjalankan perintah",
        "Read" => "Membaca file",
        "Edit" or "Write" or "NotebookEdit" => "Mengubah file",
        "Grep" or "Glob" => "Mencari di proyek",
        "WebSearch" or "WebFetch" => "Mencari di web",
        "Agent" or "Task" => "Menjalankan agen",
        _ when tool.StartsWith("mcp__") => $"Memakai {tool.Split("__")[1]}",
        _ => $"Memakai {tool}",
    };

    private static string ErrorLabel(string? error) => error switch
    {
        "rate_limit" => "Gagal: batas pemakaian tercapai",
        "authentication_failed" => "Gagal: perlu masuk ulang",
        "billing_error" => "Gagal: masalah tagihan",
        "server_error" => "Gagal: server bermasalah",
        "max_output_tokens" => "Gagal: jawaban terlalu panjang",
        _ => "Gagal karena galat API",
    };
}
