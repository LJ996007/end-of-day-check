namespace EndOfDayCheck.Core.Models;

public sealed class WorkdayInfo
{
    public required DateOnly Date { get; init; }

    public required bool IsWorkday { get; init; }

    public required bool UsedFallback { get; init; }

    public required string Title { get; init; }

    public required string Detail { get; init; }
}
