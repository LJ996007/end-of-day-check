namespace EndOfDayCheck.Core.Models;

public sealed class HolidayCalendar
{
    public int SchemaVersion { get; set; } = 1;

    public string Region { get; set; } = "CN";

    public string Source { get; set; } = string.Empty;

    public List<HolidayOverride> Overrides { get; set; } = [];
}
