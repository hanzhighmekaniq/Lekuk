using System.IO;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App;

public sealed class ReminderService(AlertService alerts, string folder)
{
    private const int SnoozeMinutes = 10;
    private readonly JsonFile<ReminderBook> _file = new(Path.Combine(folder, "pengingat.json"));
    private readonly Dictionary<int, DateTime> _snoozed = [];
    private ReminderBook? _book;

    public ReminderBook Book => _book ??= _file.Load();
    public event Action? Changed;

    public void Change(Action<ReminderBook, DateTime> change)
    {
        change(Book, DateTime.Now);
        _file.TrySave(Book);
        Changed?.Invoke();
    }

    public void Tick(DateTime now)
    {
        var due = Book.HasEnabled ? Book.Take(now) : [];
        if (due.Count > 0) _file.TrySave(Book);
        foreach (int id in _snoozed.Where(x => x.Value <= now).Select(x => x.Key).ToList())
        {
            _snoozed.Remove(id);
            if (due.All(r => r.Id != id) && Book.Items.FirstOrDefault(r => r.Id == id) is { } again) due = [.. due, again];
        }
        if (due.Count == 0) return;
        foreach (var r in due) Ring(r);
        Changed?.Invoke();
    }

    /// <summary>Halaman pengingat terbuka di notch, lengkap dengan gambarnya.</summary>
    public void Ring(Reminder r) => alerts.Show(new(r.Text, ReminderBook.Interval(r), "\uEA8F")
    {
        ImagePath = r.Image, Page = NotchPage.Reminders, Persistent = true,
        Actions = [new(T("Tunda {0} menit", SnoozeMinutes), () => _snoozed[r.Id] = DateTime.Now.AddMinutes(SnoozeMinutes))],
    });
}
