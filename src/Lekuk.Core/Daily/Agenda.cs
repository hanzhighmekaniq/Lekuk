using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace Lekuk.Core.Daily;

/// <param name="End">Tidak termasuk; acara seharian tanggal 5 berakhir tanggal 6 pukul 00.00.</param>
public sealed record AgendaItem(string Title, DateTime Start, DateTime End, bool AllDay, string SourceId, string Location = "", string Link = "")
{
    public bool IsOn(DateTime day) => Start < day.Date.AddDays(1) && (End > day.Date || Start >= day.Date);
}

/// <param name="Color">Urutan warna tetap, supaya warna kalender tidak berubah saat kalender lain dihapus.</param>
public sealed record CalendarSource(string Id, string Name, bool IsFile, int Color, bool Enabled = true);

/// <summary>Membaca acara dari berkas iCalendar, termasuk acara berulang dan zona waktu.</summary>
public static class IcsReader
{
    public static bool LooksValid(string text) => text.TrimStart('\uFEFF', ' ', '\r', '\n').StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase);

    public static string? Name(string text)
    {
        var line = text.Split('\n').Take(60).FirstOrDefault(l => l.StartsWith("X-WR-CALNAME", StringComparison.OrdinalIgnoreCase));
        string name = line?[(line.IndexOf(':') + 1)..].Trim().Replace("\\,", ",") ?? "";
        return name.Length > 0 ? name : null;
    }

    /// <summary>Semua acara yang menyentuh rentang ini, dalam jam setempat.</summary>
    public static IReadOnlyList<AgendaItem> Read(string text, string sourceId, DateTime from, DateTime to)
    {
        var items = new List<AgendaItem>();
        foreach (var calendar in CalendarCollection.Load(text))
        {
            try { items.AddRange(Expand(calendar.GetOccurrences<CalendarEvent>(Start(from)), sourceId, from, to)); }
            catch (Exception)
            {
                // Satu acara dengan aturan yang rusak tidak boleh menghilangkan seluruh kalender.
                foreach (var one in calendar.Events)
                    try { items.AddRange(Expand(one.GetOccurrences(Start(from)), sourceId, from, to)); }
                    catch (Exception) { }
            }
        }
        return [.. items.OrderBy(i => i.Start).ThenByDescending(i => i.AllDay)];

        // Mundur sebulan supaya acara panjang yang sudah berjalan tetap ikut.
        static CalDateTime Start(DateTime from) => new(DateTime.SpecifyKind(from.AddDays(-32), DateTimeKind.Utc));
    }

    private static List<AgendaItem> Expand(IEnumerable<Occurrence> occurrences, string sourceId, DateTime from, DateTime to)
    {
        var items = new List<AgendaItem>();
        foreach (var occurrence in occurrences.TakeWhileBefore(new CalDateTime(DateTime.SpecifyKind(to.AddDays(2), DateTimeKind.Utc))))
        {
            if (occurrence.Source is not CalendarEvent e || string.Equals(e.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
            bool allDay = !occurrence.Period.StartTime.HasTime;
            DateTime start = Local(occurrence.Period.StartTime), end = occurrence.Period.EffectiveEndTime is { } until ? Local(until) : start;
            if (allDay && end <= start) end = start.AddDays(1);
            if (start >= to || (end <= from && start < from)) continue;
            items.Add(new(string.IsNullOrWhiteSpace(e.Summary) ? T("(Tanpa judul)") : e.Summary.Trim(), start, end, allDay, sourceId, e.Location?.Trim() ?? "", e.Url?.ToString() ?? ""));
        }
        return items;
    }

    private static DateTime Local(CalDateTime time)
    {
        if (!time.HasTime || (time.TzId is null && !time.IsUtc)) return DateTime.SpecifyKind(time.Value, DateTimeKind.Unspecified);
        return DateTime.SpecifyKind(DateTime.SpecifyKind(time.AsUtc, DateTimeKind.Utc).ToLocalTime(), DateTimeKind.Unspecified);
    }
}

public static class MonthGrid
{
    /// <summary>42 hari yang mencakup bulan ini, dimulai dari hari pertama minggu pilihan.</summary>
    public static DateTime[] Days(DateTime month, DayOfWeek first)
    {
        var start = WeekStart(new DateTime(month.Year, month.Month, 1), first);
        return [.. Enumerable.Range(0, 42).Select(i => start.AddDays(i))];
    }

    public static DateTime WeekStart(DateTime day, DayOfWeek first) => day.Date.AddDays(-(((int)day.DayOfWeek - (int)first + 7) % 7));
}
