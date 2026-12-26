namespace Lekuk.Core.Daily;

public enum TaskGroup { Overdue, Today, Tomorrow, Later, Someday }

/// <param name="Alerted">Semua saat pengingat sampai waktu ini sudah dianggap terlewati.</param>
public sealed record TaskItem(long Id, string Title, DateTime? Start, DateTime? Due, bool AllDay, DateTime Created, DateTime? Done, DateTime Alerted, DateTime? Snooze, Repeat? Repeat = null)
{
    public DateTime? When => Start ?? Due;

    public TaskGroup Group(DateTime now)
    {
        if (When is not { } when) return TaskGroup.Someday;
        var end = Due ?? when;
        if (AllDay ? end.Date < now.Date : end < now) return TaskGroup.Overdue;
        return when.Date <= now.Date ? TaskGroup.Today : when.Date == now.Date.AddDays(1) ? TaskGroup.Tomorrow : TaskGroup.Later;
    }

    /// <summary>Jadwal berikutnya dari tugas yang berulang: setelah yang ini, dan yang belum lewat.</summary>
    public QuickTask? Following(DateTime now)
    {
        if (Repeat is null || When is not { } when) return null;
        var after = AllDay ? now.Date.AddDays(-1) : now;
        var shift = Repeat.Next(when, after > when ? after : when) - when;
        return shift <= TimeSpan.Zero ? null : new(Title, Start + shift, Due + shift, AllDay, Repeat);
    }

    /// <summary>Saat pengingat berikutnya, atau null.</summary>
    /// <param name="morning">Jam pengingat untuk tugas seharian.</param>
    public DateTime? NextAlert(TimeSpan morning)
    {
        if (Done is not null) return null;
        DateTime?[] moments = AllDay ? [Due?.Date + morning] : [Start, Due];
        return moments.Where(m => m > Alerted).Append(Snooze).Min();
    }
}

public sealed class TaskBook
{
    private readonly Store _store;
    private List<TaskItem> _open = [];

    public TaskBook(Store store)
    {
        _store = store;
        Load();
    }

    /// <summary>Yang belum selesai, menurut jadwal.</summary>
    public IReadOnlyList<TaskItem> Open => _open;
    public int DoneToday { get; private set; }

    /// <summary>Bagian yang sudah selesai, 0 sampai 1: yang selesai hari ini dibanding semua tugas, termasuk yang tanpa jadwal atau untuk hari lain.</summary>
    public double Progress => DoneToday + _open.Count is var all && all > 0 ? DoneToday / (double)all : 0;

    public IReadOnlyList<TaskItem> RecentDone(int count) =>
        _store.Read($"SELECT {Columns} FROM task WHERE done IS NOT NULL ORDER BY done DESC LIMIT $n", Map, ("$n", count));

    /// <summary>Tugas berjadwal dalam rentang, termasuk yang sudah selesai, untuk kalender.</summary>
    public IReadOnlyList<TaskItem> Between(DateTime from, DateTime to) =>
        _store.Read($"SELECT {Columns} FROM task WHERE coalesce(start, due) < $to AND coalesce(due, start) >= $from ORDER BY coalesce(start, due)", Map, ("$from", from), ("$to", to));

    public long Add(QuickTask task, DateTime now)
    {
        long id = _store.Insert("INSERT INTO task(title, start, due, all_day, created, alerted, repeat) VALUES($title, $start, $due, $all, $now, $now, $repeat)",
            ("$title", task.Title), ("$start", task.Start), ("$due", task.Due), ("$all", task.AllDay), ("$now", now), ("$repeat", task.Repeat?.Code));
        Load();
        return id;
    }

    /// <summary>Pengulangannya tetap, kecuali kalimat barunya menyebut yang lain atau jadwalnya dihapus.</summary>
    public void Update(long id, QuickTask task, DateTime now) =>
        Change($"UPDATE task SET title=$title, start=$start, due=$due, all_day=$all, alerted=$now, snooze=NULL, repeat={(task.When is null ? "NULL" : "coalesce($repeat, repeat)")} WHERE id=$id",
            ("$repeat", task.Repeat?.Code), ("$title", task.Title), ("$start", task.Start), ("$due", task.Due), ("$all", task.AllDay), ("$now", now), ("$id", id));

    /// <summary>Tugas yang berulang langsung dijadwalkan lagi untuk berikutnya; yang selesai tercatat sebagai tugas biasa.</summary>
    public void SetDone(long id, bool done, DateTime now)
    {
        // Berikutnya dulu: bila penyimpanannya gagal di tengah, pengulangannya tidak hilang.
        if (done && _open.Find(t => t.Id == id)?.Following(now) is { } next) Add(next, now);
        Change($"UPDATE task SET done=$done, snooze=NULL, alerted=$now{(done ? ", repeat=NULL" : "")} WHERE id=$id", ("$done", done ? now : null), ("$now", now), ("$id", id));
    }

    public void StopRepeating(long id) => Change("UPDATE task SET repeat=NULL WHERE id=$id", ("$id", id));

    public void Snooze(long id, DateTime until) => Change("UPDATE task SET snooze=$until WHERE id=$id", ("$until", until), ("$id", id));

    public void Delete(long id) => Change("DELETE FROM task WHERE id=$id", ("$id", id));

    /// <summary>Mengembalikan tugas yang baru dihapus, lengkap dengan nomornya.</summary>
    public void Restore(TaskItem t) =>
        Change("INSERT OR IGNORE INTO task(id, title, start, due, all_day, created, done, alerted, snooze, repeat) VALUES($id, $title, $start, $due, $all, $created, $done, $alerted, $snooze, $repeat)",
            ("$repeat", t.Repeat?.Code), ("$id", t.Id), ("$title", t.Title), ("$start", t.Start), ("$due", t.Due), ("$all", t.AllDay), ("$created", t.Created), ("$done", t.Done), ("$alerted", t.Alerted), ("$snooze", t.Snooze));

    /// <summary>Tugas yang waktunya diingatkan sekarang; masing-masing hanya sekali.</summary>
    public IReadOnlyList<TaskItem> TakeAlerts(DateTime now, TimeSpan morning)
    {
        var due = _open.Where(t => t.NextAlert(morning) <= now).ToList();
        if (due.Count == 0) return [];
        foreach (var task in due) _store.Run("UPDATE task SET alerted=$now, snooze=NULL WHERE id=$id", ("$now", now), ("$id", task.Id));
        Load();
        return due;
    }

    public void Refresh(DateTime now) => DoneToday = CountDone(now);

    private int CountDone(DateTime now) => (int)_store.Read("SELECT count(*) FROM task WHERE done >= $day", r => r.GetInt64(0), ("$day", now.Date))[0];

    private void Change(string sql, params (string, object?)[] values)
    {
        _store.Run(sql, values);
        Load();
    }

    private const string Columns = "id, title, start, due, all_day, created, done, alerted, snooze, repeat";

    private static TaskItem Map(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), Store.TimeOrNull(r, 2), Store.TimeOrNull(r, 3),
        r.GetBoolean(4), Store.Time(r, 5), Store.TimeOrNull(r, 6), Store.Time(r, 7), Store.TimeOrNull(r, 8), r.IsDBNull(9) ? null : Repeat.Parse(r.GetString(9)));

    private void Load()
    {
        _open = [.. _store.Read($"SELECT {Columns} FROM task WHERE done IS NULL", Map).OrderBy(t => t.When ?? DateTime.MaxValue).ThenBy(t => t.Created)];
        DoneToday = CountDone(DateTime.Now);
    }
}

public static class TaskText
{
    /// <summary>"Besok, 10.00", "Jum, 25 Des", "10.00 - 11.00".</summary>
    public static string Schedule(QuickTask t, DateTime now) => Schedule(t.Start, t.Due, t.AllDay, now);
    public static string Schedule(TaskItem t, DateTime now) => Schedule(t.Start, t.Due, t.AllDay, now);

    private static string Schedule(DateTime? start, DateTime? due, bool allDay, DateTime now)
    {
        if ((start ?? due) is not { } first) return "";
        string day = Day(first, now);
        if (allDay) return day;
        string time = Clock(first);
        if (start is not null && due is { } end) time += end.Date == first.Date ? $" - {Clock(end)}" : $" - {Day(end, now)} {Clock(end)}";
        else if (start is not null) time = T("mulai {0}", time);
        return first.Date == now.Date ? time : $"{day}, {time}";
    }

    public static string Clock(DateTime time) => L.Clock(time);
    private static string Typed(DateTime time) => L.TypedClock(TimeOnly.FromDateTime(time));

    public static string Day(DateTime date, DateTime now) => Capital(DayInline(date, now));

    /// <summary>Untuk di tengah kalimat: "besok", tetapi nama hari mengikuti aturan bahasanya.</summary>
    public static string DayInline(DateTime date, DateTime now) => (date.Date - now.Date).Days switch
    {
        0 => Inline(T("Hari ini")),
        1 => Inline(T("Besok")),
        -1 => Inline(T("Kemarin")),
        _ => Date(date, date.Year == now.Year ? "ddd, d MMM" : "ddd, d MMM yyyy"),
    };

    /// <summary>Bentuk yang bisa diketik ulang, untuk mengubah tugas.</summary>
    public static string Editable(TaskItem t)
    {
        if (t.When is not { } first) return t.Title;
        string text = $"{t.Title} {Date(first, "d MMM yyyy")}";
        if (t.AllDay) return text;
        if (t.Start is not null && t.Due is { } end) return $"{text} {Typed(first)}-{Typed(end)}";
        return $"{text} {(t.Start is not null ? QuickText.StartWord + " " : "")}{Typed(first)}";
    }
}
