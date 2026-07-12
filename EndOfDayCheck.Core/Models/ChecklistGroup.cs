namespace EndOfDayCheck.Core.Models;

public sealed class ChecklistGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    public string BadgeText { get; set; } = string.Empty;

    public int SortOrder { get; set; }
}
