namespace EndOfDayCheck.Core.Models;

public sealed class ChecklistTemplateItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Title { get; set; } = string.Empty;

    public string GroupId { get; set; } = string.Empty;

    public int SortOrder { get; set; }
}
