namespace Lekuk.Core;

public static class AiText
{
    public static string Short(AiSession s, DateTimeOffset now) => s.State switch
    {
        AiState.Working when IsQuiet(s, now) => T("Tidak ada kabar"),
        AiState.Working => T("Bekerja"),
        AiState.NeedsPermission => T("Perlu izin"),
        AiState.NeedsReply => T("Perlu jawaban"),
        AiState.Done => T("Selesai"),
        AiState.Failed => T("Gagal"),
        AiState.Stopped => T("Dihentikan"),
        _ => T("Siap"),
    };

    public static string Detail(AiSession s, DateTimeOffset now) => s.State switch
    {
        AiState.Working when IsQuiet(s, now) => T("Tidak ada kabar lebih dari 30 menit"),
        AiState.Working => s.Tool is null ? T("Berpikir") : ToolLabel(s.Tool),
        AiState.NeedsPermission => s.Tool is null ? T("Perlu izin") : T("Perlu izin: {0}", ToolLabel(s.Tool).ToLowerInvariant()),
        AiState.NeedsReply => T("Menunggu balasan Anda"),
        AiState.Done when s.BackgroundTasks > 0 => T("Selesai, {0} tugas latar berjalan", s.BackgroundTasks),
        AiState.Failed => ErrorLabel(s.Error),
        _ => Short(s, now),
    };

    public static string Elapsed(TimeSpan time) => time.TotalMinutes < 1 ? T("{0} dtk", Math.Max(0, (int)time.TotalSeconds))
        : time.TotalHours < 1 ? T("{0} mnt", (int)time.TotalMinutes)
        : T("{0} jam {1} mnt", (int)time.TotalHours, time.Minutes);

    private static bool IsQuiet(AiSession s, DateTimeOffset now) => now - s.LastEvent > AiSessions.QuietAfter;

    private static string ToolLabel(string tool) => tool switch
    {
        "Bash" or "PowerShell" => T("Menjalankan perintah"),
        "Read" => T("Membaca file"),
        "Edit" or "Write" or "NotebookEdit" => T("Mengubah file"),
        "Grep" or "Glob" => T("Mencari di proyek"),
        "WebSearch" or "WebFetch" => T("Mencari di web"),
        "Agent" or "Task" => T("Menjalankan agen"),
        _ when tool.StartsWith("mcp__") => T("Memakai {0}", tool.Split("__")[1]),
        _ => T("Memakai {0}", tool),
    };

    private static string ErrorLabel(string? error) => error switch
    {
        "rate_limit" => T("Gagal: batas pemakaian tercapai"),
        "authentication_failed" => T("Gagal: perlu masuk ulang"),
        "billing_error" => T("Gagal: masalah tagihan"),
        "server_error" => T("Gagal: server bermasalah"),
        "max_output_tokens" => T("Gagal: jawaban terlalu panjang"),
        _ => T("Gagal karena galat API"),
    };
}
