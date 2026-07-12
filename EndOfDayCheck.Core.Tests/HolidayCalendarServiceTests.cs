using EndOfDayCheck.Core.Models;
using EndOfDayCheck.Core.Services;

namespace EndOfDayCheck.Core.Tests;

public sealed class HolidayCalendarServiceTests
{
    private readonly HolidayCalendarService _service = new();

    [Fact]
    public void WorkdayWithoutOverride_UsesRegularWeekdayRules()
    {
        var calendar = Create2026Calendar();

        var info = _service.GetWorkdayInfo(calendar, new DateOnly(2026, 3, 17));

        Assert.True(info.IsWorkday);
        Assert.False(info.UsedFallback);
        Assert.Equal("常规工作日", info.Detail);
    }

    [Fact]
    public void WeekendWithoutOverride_IsNonWorkday()
    {
        var calendar = Create2026Calendar();

        var info = _service.GetWorkdayInfo(calendar, new DateOnly(2026, 3, 14));

        Assert.False(info.IsWorkday);
        Assert.False(info.UsedFallback);
        Assert.Equal("周末", info.Detail);
    }

    [Fact]
    public void HolidayOverride_WinsOverWeekday()
    {
        var calendar = Create2026Calendar();

        var info = _service.GetWorkdayInfo(calendar, new DateOnly(2026, 1, 1));

        Assert.False(info.IsWorkday);
        Assert.Equal("元旦", info.Detail);
    }

    [Fact]
    public void MakeupWorkdayOverride_WinsOverWeekend()
    {
        var calendar = Create2026Calendar();

        var info = _service.GetWorkdayInfo(calendar, new DateOnly(2026, 1, 4));

        Assert.True(info.IsWorkday);
        Assert.Equal("元旦调休补班", info.Detail);
    }

    [Fact]
    public void MissingYear_FallsBackToWeekdayRules()
    {
        var calendar = Create2026Calendar();

        var info = _service.GetWorkdayInfo(calendar, new DateOnly(2027, 1, 4));

        Assert.True(info.IsWorkday);
        Assert.True(info.UsedFallback);
        Assert.Contains("未内置 2027 年节假日数据", info.Detail);
    }

    [Fact]
    public void GetMissingYears_ReturnsYearsWithoutOverrides()
    {
        var calendar = Create2026Calendar();

        var missingYears = _service.GetMissingYears(calendar, [2026, 2027, 2028]);

        Assert.Equal([2027, 2028], missingYears);
    }

    private static HolidayCalendar Create2026Calendar()
    {
        return new HolidayCalendar
        {
            Overrides =
            [
                new HolidayOverride { Date = new DateOnly(2026, 1, 1), IsWorkday = false, Name = "元旦" },
                new HolidayOverride { Date = new DateOnly(2026, 1, 4), IsWorkday = true, Name = "元旦调休补班" }
            ]
        };
    }
}
