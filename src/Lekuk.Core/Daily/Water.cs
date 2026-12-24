namespace Lekuk.Core.Daily;

public sealed record WaterPlan(int Goal, bool Remind, int IntervalMinutes, int FromHour, int ToHour)
{
    /// <summary>Pengingat berikutnya, atau null bila dimatikan.</summary>
    /// <param name="last">Minum atau pengingat terakhir, mana yang lebih baru.</param>
    public DateTime? Next(DateTime now, DateTime? last, DateTime? snooze, int total)
    {
        if (!Remind) return null;
        var interval = TimeSpan.FromMinutes(IntervalMinutes);
        DateTime from = now.Date.AddHours(FromHour), to = now.Date.AddHours(ToHour);
        var tomorrow = from.AddDays(1) + interval;
        if (total >= Goal || now >= to) return tomorrow;
        if (snooze is { } until && until > now.Date) return until < to ? until : tomorrow;
        var next = (last > from ? last.Value : from) + interval;
        return next <= to ? next : tomorrow;
    }
}

public sealed class WaterBook(Store store)
{
    public void Add(int ml, DateTime now) => store.Insert("INSERT INTO water(at, ml) VALUES($at, $ml)", ("$at", now), ("$ml", ml));

    /// <summary>Membatalkan catatan terakhir hari ini.</summary>
    public bool Undo(DateTime now) =>
        store.Run("DELETE FROM water WHERE id=(SELECT id FROM water WHERE at >= $day ORDER BY id DESC LIMIT 1)", ("$day", now.Date)) > 0;

    public void ClearDay(DateTime now) => store.Run("DELETE FROM water WHERE at >= $day", ("$day", now.Date));

    public DateTime? Last(DateTime now) =>
        store.Read("SELECT at FROM water WHERE at >= $day ORDER BY at DESC LIMIT 1", r => Store.Time(r, 0), ("$day", now.Date)).Select(t => (DateTime?)t).FirstOrDefault();

    /// <summary>Jumlah per hari, hari ini paling akhir.</summary>
    public IReadOnlyList<(DateTime Day, int Ml)> Days(int count, DateTime now)
    {
        var first = now.Date.AddDays(1 - count);
        var totals = store.Read("SELECT substr(at, 1, 10), sum(ml) FROM water WHERE at >= $from GROUP BY 1", r => (r.GetString(0), r.GetInt32(1)), ("$from", first))
            .ToDictionary(x => x.Item1, x => x.Item2);
        return [.. Enumerable.Range(0, count).Select(i => first.AddDays(i)).Select(d => (d, totals.GetValueOrDefault(d.ToString("yyyy-MM-dd"))))];
    }

    /// <summary>"250 ml", "1,25 L".</summary>
    public static string Volume(int ml) => Fixed(ml < 1000 ? T("{0} ml", ml) : T("{0} L", (ml / 1000m).ToString("0.##", Culture)));
}
