using Lekuk.Core.Daily;

namespace Lekuk.Tests;

public class HolidayTests
{
    [Theory]
    [InlineData(2026, 17)]
    [InlineData(2027, 18)]
    public void Indonesian_calendar_matches_joint_decree(int year, int national)
    {
        var marks = Enumerable.Range(0, new DateTime(year, 12, 31).DayOfYear)
            .SelectMany(i => HolidayCalendar.On(new DateTime(year, 1, 1).AddDays(i))).ToList();
        Assert.Equal(national, marks.Count(m => m.Kind == HolidayKind.National));
        Assert.Equal(8, marks.Count(m => m.Kind == HolidayKind.Leave));
    }

    [Fact]
    public void Observances_never_displace_public_holidays()
    {
        var day = new DateTime(2026, 3, 22);
        Assert.Equal([HolidayKind.National, HolidayKind.International], HolidayCalendar.On(day).Select(m => m.Kind));
        Assert.Equal(HolidayKind.International, Assert.Single(HolidayCalendar.On(day, false)).Kind);
        Assert.Equal(HolidayKind.Leave, Assert.Single(HolidayCalendar.On(new(2027, 12, 24))).Kind);
        Assert.Empty(HolidayCalendar.On(day, false, false));
        Assert.Empty(HolidayCalendar.On(new(2028, 3, 21)));
        Assert.Equal(HolidayKind.National, Assert.Single(HolidayCalendar.On(new(2028, 8, 17))).Kind);
    }
}
