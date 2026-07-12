namespace EndOfDayCheck.Core.Models;

public sealed class ChecklistItemProgress
{
    public bool IsCompleted { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}
