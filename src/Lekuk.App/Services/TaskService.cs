using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App;

public sealed class TaskService(SettingsService settings, AlertService alerts, Store store)
{
    private DateTime _day = DateTime.Today;

    public TaskBook Book { get; } = new(store);
    public event Action? Changed;

    /// <summary>Yang harus diperhatikan hari ini: terlambat dan berjadwal hari ini.</summary>
    public int LeftToday => Book.Open.Count(t => t.Group(DateTime.Now) is TaskGroup.Overdue or TaskGroup.Today);

    /// <summary>Bagian tugas hari ini yang sudah selesai, 0 sampai 1.</summary>
    public double Progress => Book.DoneToday + LeftToday is var all && all > 0 ? Book.DoneToday / (double)all : 0;

    public void Change(Action<TaskBook, DateTime> change)
    {
        change(Book, DateTime.Now);
        Changed?.Invoke();
    }

    public void Tick(DateTime now)
    {
        if (_day != now.Date)
        {
            _day = now.Date;
            Book.Refresh(now);
            Changed?.Invoke();
        }
        if (!settings.Current.TaskAlerts) return;
        var due = Book.TakeAlerts(now, TimeSpan.FromHours(settings.Current.TaskMorningHour));
        if (due.Count == 0) return;
        Changed?.Invoke();
        // Setelah laptop lama mati, satu ringkasan lebih berguna daripada deretan pesan.
        if (due.Count > 2)
        {
            alerts.Show(new(T("{0} tugas perlu perhatian", due.Count), string.Join(", ", due.Take(3).Select(t => t.Title)), "\uE9D5"));
            return;
        }
        foreach (var task in due) alerts.Show(Reminder(task, now));
    }

    private Alert Reminder(TaskItem task, DateTime now)
    {
        string schedule = TaskText.Schedule(task, now);
        bool starting = task.Start is { } start && (task.Due is null || Math.Abs((now - start).TotalMinutes) < Math.Abs((now - task.Due.Value).TotalMinutes));
        string body = task.AllDay ? T("Jadwalnya {0}", TaskText.DayInline(task.When ?? now, now)) : starting ? T("Mulai sekarang. {0}", schedule) : T("Tenggatnya {0}", schedule);
        return new(task.Title, body, "\uE9D5")
        {
            Persistent = true,
            Actions =
            [
                new(T("Selesai"), () => Change((b, t) => b.SetDone(task.Id, true, t))),
                .. new[] { 5, 10, 15 }.Select(m => new AlertAction(T("{0} menit", m), () => Change((b, t) => b.Snooze(task.Id, t.AddMinutes(m))))),
            ],
        };
    }
}
