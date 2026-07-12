using EndOfDayCheck.Core.Models;

namespace EndOfDayCheck.Core.Services;

public sealed class HolidayCalendarService
{
    public WorkdayInfo GetWorkdayInfo(HolidayCalendar calendar, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(calendar);

        var overrideItem = calendar.Overrides.FirstOrDefault(item => item.Date == date);
        if (overrideItem is not null)
        {
            return new WorkdayInfo
            {
                Date = date,
                IsWorkday = overrideItem.IsWorkday,
                UsedFallback = false,
                Title = overrideItem.IsWorkday ? "工作日" : "非工作日",
                Detail = string.IsNullOrWhiteSpace(overrideItem.Name)
                    ? (overrideItem.IsWorkday ? "节假日调休补班" : "法定节假日")
                    : overrideItem.Name
            };
        }

        var hasYearData = calendar.Overrides.Any(item => item.Date.Year == date.Year);
        if (!hasYearData)
        {
            var isWeekday = IsRegularWeekday(date);
            return new WorkdayInfo
            {
                Date = date,
                IsWorkday = isWeekday,
                UsedFallback = true,
                Title = isWeekday ? "工作日" : "非工作日",
                Detail = $"未内置 {date.Year} 年节假日数据，已按周一到周五回退判断"
            };
        }

        if (IsRegularWeekday(date))
        {
            return new WorkdayInfo
            {
                Date = date,
                IsWorkday = true,
                UsedFallback = false,
                Title = "工作日",
                Detail = "常规工作日"
            };
        }

        return new WorkdayInfo
        {
            Date = date,
            IsWorkday = false,
            UsedFallback = false,
            Title = "非工作日",
            Detail = "周末"
        };
    }

    public IReadOnlyList<int> GetMissingYears(HolidayCalendar calendar, IEnumerable<int> years)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(years);

        var availableYears = calendar.Overrides.Select(item => item.Date.Year).ToHashSet();
        return years.Distinct().Where(year => !availableYears.Contains(year)).OrderBy(year => year).ToList();
    }

    private static bool IsRegularWeekday(DateOnly date)
    {
        return date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday;
    }
}
