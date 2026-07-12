namespace EndOfDayCheck.Core.Models;

public sealed class AppSettings
{
    public bool LaunchAtLogin { get; set; } = true;

    public bool AlwaysOnTop { get; set; } = true;

    public double WindowOpacity { get; set; } = 0.9;

    public double? WindowLeft { get; set; }

    public double? WindowTop { get; set; }

    public double? WindowWidth { get; set; }

    public double? WindowHeight { get; set; }

    public bool CompletedSectionExpanded { get; set; }

    public List<int> AcknowledgedMissingHolidayYears { get; set; } = [];

    public string? SelectedGroupId { get; set; }

    public List<ChecklistGroup> Groups { get; set; } = [];

    public List<ChecklistTemplateItem> TemplateItems { get; set; } = [];
}
