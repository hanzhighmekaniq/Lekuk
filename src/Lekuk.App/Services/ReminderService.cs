using System.IO;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App;

public sealed class ReminderService(AlertService alerts, string folder)
{
    private readonly JsonFile<ReminderBook> _file = new(Path.Combine(folder, "pengingat.json"));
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
        if (!Book.HasEnabled) return;
        var due = Book.Take(now);
        if (due.Count == 0) return;
        _file.TrySave(Book);
        foreach (var r in due) alerts.Show(new(r.Text, ReminderBook.Interval(r), "\uEA8F") { ImagePath = r.Image });
        Changed?.Invoke();
    }
}
