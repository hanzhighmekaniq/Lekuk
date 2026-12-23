using System.Globalization;
using Lekuk.Core.Daily;

namespace Lekuk.Tests;

public sealed class AgendaTests
{
    private static string Calendar(params string[] events) => "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//uji//ID\r\nX-WR-CALNAME:Kerja\\, tim\r\n"
        + string.Concat(events.Select((e, i) => $"BEGIN:VEVENT\r\n{(e.StartsWith("UID:") ? "" : $"UID:{i}\r\n")}{e.Trim().Replace("\n", "\r\n")}\r\nEND:VEVENT\r\n")) + "END:VCALENDAR\r\n";

    private static string[] Read(string ics, string from, string to) =>
        [.. IcsReader.Read(ics, "a", Day(from), Day(to)).Select(i => $"{i.Start:dd/MM HH:mm} {i.End:dd/MM HH:mm} {i.Title}")];
    private static DateTime Day(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture);
    private static string Local(string utc) => DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture).ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);

    [Fact]
    public void Converts_time_zones_to_local_clock()
    {
        string ics = Calendar(
            "\nDTSTART:20261224T030000Z\nDTEND:20261224T040000Z\nSUMMARY:UTC",
            "\nDTSTART;TZID=America/New_York:20261224T090000\nDTEND;TZID=America/New_York:20261224T093000\nSUMMARY:New York",
            "\nDTSTART;TZID=\"SE Asia Standard Time\":20261224T100000\nDURATION:PT45M\nSUMMARY:Nama Windows",
            "\nDTSTART:20261224T080000\nDTEND:20261224T083000\nSUMMARY:Mengambang");
        var items = Read(ics, "2026-12-23", "2026-12-26");
        Assert.Contains($"{Local("2026-12-24T03:00Z")} {Local("2026-12-24T04:00Z")} UTC", items);
        Assert.Contains($"{Local("2026-12-24T14:00Z")} {Local("2026-12-24T14:30Z")} New York", items);
        Assert.Contains($"{Local("2026-12-24T03:00Z")} {Local("2026-12-24T03:45Z")} Nama Windows", items);
        Assert.Contains("24/12 08:00 24/12 08:30 Mengambang", items);
    }

    [Fact]
    public void Expands_recurrence_with_exceptions_and_moved_instance()
    {
        string ics = Calendar(
            "UID:rapat\nDTSTART:20261207T090000\nDTEND:20261207T100000\nRRULE:FREQ=WEEKLY;COUNT=5\nEXDATE:20261221T090000\nSUMMARY:Rapat",
            "UID:rapat\nRECURRENCE-ID:20261228T090000\nDTSTART:20261229T130000\nDTEND:20261229T140000\nSUMMARY:Rapat pindah");
        Assert.Equal(["07/12 09:00 07/12 10:00 Rapat", "14/12 09:00 14/12 10:00 Rapat", "29/12 13:00 29/12 14:00 Rapat pindah", "04/01 09:00 04/01 10:00 Rapat"],
            Read(ics, "2026-12-01", "2027-02-01"));
        Assert.Equal(["14/12 09:00 14/12 10:00 Rapat"], Read(ics, "2026-12-14", "2026-12-15"));
    }

    [Fact]
    public void Endless_recurrence_and_long_events_are_bounded_by_the_range()
    {
        string ics = Calendar(
            "\nDTSTART;VALUE=DATE:20200101\nRRULE:FREQ=YEARLY\nSUMMARY:Tahun baru",
            "\nDTSTART;VALUE=DATE:20261224\nDTEND;VALUE=DATE:20261227\nSUMMARY:Libur",
            "\nDTSTART:20261224T100000\nDTEND:20261224T110000\nSTATUS:CANCELLED\nSUMMARY:Batal",
            "\nDTSTART:20261225T100000");
        var items = IcsReader.Read(ics, "a", Day("2026-12-25"), Day("2027-01-05"));
        Assert.Equal(["Libur", "(Tanpa judul)", "Tahun baru"], items.Select(i => i.Title));
        Assert.True(items[0].AllDay && items[0].IsOn(Day("2026-12-26")) && !items[0].IsOn(Day("2026-12-27")));
        Assert.True(items[1].IsOn(Day("2026-12-25")));
        Assert.Equal("Kerja, tim", IcsReader.Name(ics));
    }

    [Fact]
    public void Reads_real_public_holiday_calendar()
    {
        string ics = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "libur.ics"));
        Assert.True(IcsReader.LooksValid(ics));
        Assert.False(IcsReader.LooksValid("<!DOCTYPE html><html></html>"));
        Assert.Equal("Hari libur di Indonesia", IcsReader.Name(ics));
        var items = IcsReader.Read(ics, "libur", Day("2026-08-01"), Day("2026-09-01"));
        Assert.Contains(items, i => i.AllDay && i.Start == Day("2026-08-17"));
    }

    [Fact]
    public void Month_grid_follows_first_day_of_week()
    {
        Assert.Equal(Day("2026-11-30"), MonthGrid.Days(Day("2026-12-24"), DayOfWeek.Monday)[0]);
        Assert.Equal(Day("2026-11-29"), MonthGrid.Days(Day("2026-12-24"), DayOfWeek.Sunday)[0]);
        Assert.Equal(Day("2027-01-10"), MonthGrid.Days(Day("2026-12-24"), DayOfWeek.Monday)[^1]);
    }

    [Theory]
    [InlineData("rapat jam 10", "28/12 10:00", false)]
    [InlineData("beli kado", "28/12 00:00", true)]
    [InlineData("rapat besok jam 10", "25/12 10:00", false)]
    [InlineData("jemput adik jumat", "25/12 00:00", true)]
    public void Task_typed_in_calendar_uses_selected_day(string text, string due, bool allDay)
    {
        var task = QuickText.TaskOn(text, Day("2026-12-28"), Day("2026-12-24 14:05"));
        Assert.Equal((due, allDay), (task.Due!.Value.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture), task.AllDay));
    }
}
