namespace EndOfDayCheck.Core.Models;

public sealed class HolidayOverride
{
    public DateOnly Date { get; set; }

    public bool IsWorkday { get; set; }

    public string Name { get; set; } = string.Empty;
}
