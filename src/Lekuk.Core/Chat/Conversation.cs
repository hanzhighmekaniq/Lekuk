namespace Lekuk.Core.Chat;

public enum AnswerState { Waiting, Writing, Done, Stopped, Failed }

/// <summary>Satu pertanyaan beserta jawabannya.</summary>
public sealed class ChatEntry(string question, string model)
{
    public string Question { get; } = question;
    /// <summary>Nama model yang menjawab.</summary>
    public string Model { get; internal set; } = model;
    public string Answer { get; internal set; } = "";
    public AnswerState State { get; internal set; }
    public ChatError Error { get; internal set; }
    public string Detail { get; internal set; } = "";
    public bool IsBusy => State is AnswerState.Waiting or AnswerState.Writing;
}

/// <summary>Percakapan yang sedang berjalan. Hanya ada di memori.</summary>
public sealed class Conversation
{
    /// <summary>Tanya jawab terbaru yang ikut dikirim sebagai konteks.</summary>
    private const int Remembered = 30;

    private readonly List<ChatEntry> _entries = [];

    public IReadOnlyList<ChatEntry> Entries => _entries;
    public ChatEntry? Last => _entries.Count > 0 ? _entries[^1] : null;
    public bool IsBusy => Last?.IsBusy == true;

    public ChatEntry Ask(string question, string model)
    {
        var entry = new ChatEntry(question.Trim(), model);
        _entries.Add(entry);
        return entry;
    }

    /// <summary>Mengulang pertanyaan terakhir, misalnya setelah gagal atau dengan model lain.</summary>
    public ChatEntry? Retry(string model)
    {
        if (Last is not { IsBusy: false } last) return null;
        _entries.RemoveAt(_entries.Count - 1);
        return Ask(last.Question, model);
    }

    public void Append(string text)
    {
        if (Last is not { IsBusy: true } last || text.Length == 0) return;
        last.Answer += text;
        last.State = AnswerState.Writing;
    }

    public void Finish()
    {
        if (Last is not { IsBusy: true } last) return;
        if (string.IsNullOrWhiteSpace(last.Answer)) { Fail(ChatError.Unknown); return; }
        last.State = AnswerState.Done;
    }

    public void Stop()
    {
        if (Last is { IsBusy: true } last) last.State = AnswerState.Stopped;
    }

    public void Fail(ChatError error, string detail = "")
    {
        if (Last is not { IsBusy: true } last) return;
        // Jawaban yang ditolak di tengah jalan tidak boleh dipakai.
        if (error == ChatError.Refused) last.Answer = "";
        (last.State, last.Error, last.Detail) = (AnswerState.Failed, error, detail);
    }

    public void Clear() => _entries.Clear();

    /// <summary>Isi yang dikirim: hanya pertanyaan yang terjawab, lalu pertanyaan terakhir.</summary>
    public IReadOnlyList<ChatTurn> Turns()
    {
        if (Last is not { } last) return [];
        var turns = new List<ChatTurn>();
        foreach (var entry in _entries.SkipLast(1).Where(e => !string.IsNullOrWhiteSpace(e.Answer)).TakeLast(Remembered))
        {
            turns.Add(new(true, entry.Question));
            turns.Add(new(false, entry.Answer.TrimEnd()));
        }
        turns.Add(new(true, last.Question));
        return turns;
    }
}

public static class ChatText
{
    /// <summary>Petunjuk untuk AI; hanya berisi tanggal dan pengaturan yang ditulis pengguna sendiri.</summary>
    public static string System(DateTime today, string extra)
    {
        string text = $"""
            You answer questions in a small panel at the top of the user's screen, so be direct and brief: lead with the answer, and add detail only when it is needed or asked for.
            Reply in the language the user writes in. Use simple Markdown only (short paragraphs, lists, bold, code blocks); avoid tables and headings for short answers.
            Today is {today:yyyy-MM-dd}.
            """;
        return string.IsNullOrWhiteSpace(extra) ? text : text + "\n\nThe user's own instructions:\n" + extra.Trim();
    }

    public static string Explain(ChatError error, string provider, string model) => error switch
    {
        ChatError.BadKey => T("API key {0} ditolak. Periksa atau ganti kuncinya.", provider),
        ChatError.NoCredit => T("Saldo atau kuota {0} habis. Isi ulang di situsnya, lalu coba lagi.", provider),
        ChatError.RateLimited => T("Terlalu banyak permintaan ke {0}. Tunggu sebentar, lalu coba lagi.", provider),
        ChatError.Overloaded => T("{0} sedang bermasalah atau terlalu sibuk. Coba lagi sebentar lagi.", provider),
        ChatError.ModelNotFound => T("Model {0} tidak tersedia untuk kunci ini. Pilih model lain.", model),
        ChatError.Forbidden => T("Kunci {0} ini tidak punya izin untuk permintaan tersebut.", provider),
        ChatError.TooLong => T("Percakapannya terlalu panjang untuk model ini. Mulai obrolan baru."),
        ChatError.CutOff => T("Jawaban terpotong karena mencapai batas panjang."),
        ChatError.Refused => T("{0} menolak menjawab pertanyaan ini.", provider),
        ChatError.Offline => T("Tidak bisa terhubung ke {0}. Periksa koneksi internet.", provider),
        ChatError.Timeout => T("{0} terlalu lama tidak menjawab.", provider),
        _ => T("Jawaban gagal didapat."),
    };
}
