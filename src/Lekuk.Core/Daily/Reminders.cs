using System.Text.Json.Serialization;

namespace Lekuk.Core.Daily;

/// <param name="EveryMinutes">Jarak pengulangan, dipakai bila <paramref name="At"/> kosong.</param>
/// <param name="At">Jam tetap setiap hari.</param>
/// <param name="Last">Bunyi terakhir, atau saat dibuat.</param>
public sealed record Reminder(int Id, string Text, int EveryMinutes, TimeOnly? At, DateTime Last, bool Enabled = true, string? Image = null)
{
    public DateTime Next()
    {
        if (At is not { } at) return Last.AddMinutes(EveryMinutes);
        var today = Last.Date + at.ToTimeSpan();
        return today > Last ? today : today.AddDays(1);
    }
}

public sealed class ReminderBook
{
    public List<Reminder> Items { get; set; } = [];

    public void Add(QuickReminder r, DateTime now) =>
        Items.Add(new(Items.Count == 0 ? 1 : Items.Max(x => x.Id) + 1, r.Text, r.EveryMinutes, r.At, now));

    public void Change(int id, Func<Reminder, Reminder> change) => Items = [.. Items.Select(x => x.Id == id ? change(x) : x)];

    /// <summary>Yang berbunyi sekarang. Setelah laptop tidur lama, masing-masing cukup sekali.</summary>
    public IReadOnlyList<Reminder> Take(DateTime now)
    {
        var due = Items.Where(x => x.Enabled && x.Next() <= now).ToList();
        foreach (var item in due) Change(item.Id, x => x with { Last = now });
        return due;
    }

    [JsonIgnore] public bool HasEnabled => Items.Any(x => x.Enabled);

    public static string Interval(Reminder r) => r.At is { } at ? T("Setiap hari {0}", at.ToString("HH.mm", Culture))
        : r.EveryMinutes % 1440 == 0 ? T("Setiap {0} hari", r.EveryMinutes / 1440)
        : r.EveryMinutes % 60 == 0 ? T("Setiap {0} jam", r.EveryMinutes / 60) : T("Setiap {0} menit", r.EveryMinutes);
}
