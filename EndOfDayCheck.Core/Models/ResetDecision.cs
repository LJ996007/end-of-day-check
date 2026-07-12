namespace EndOfDayCheck.Core.Models;

public sealed class ResetDecision
{
    public required WorkdayInfo TodayInfo { get; init; }

    public bool DidReset { get; init; }

    public bool StateChanged { get; init; }
}
