namespace EndOfDayCheck.Core.Models;

public sealed class AppState
{
    public Dictionary<string, ChecklistItemProgress> ItemStates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public DateOnly? LastResetDate { get; set; }

    public DateOnly? LastSuccessNotificationDate { get; set; }

    public Dictionary<string, DateOnly> GroupSuccessNotificationDates { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
