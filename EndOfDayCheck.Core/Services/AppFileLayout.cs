namespace EndOfDayCheck.Core.Services;

public sealed class AppFileLayout
{
    public AppFileLayout(string dataDirectory)
    {
        DataDirectory = dataDirectory ?? throw new ArgumentNullException(nameof(dataDirectory));
        SettingsPath = Path.Combine(DataDirectory, "settings.json");
        StatePath = Path.Combine(DataDirectory, "state.json");
        HolidayCalendarPath = Path.Combine(DataDirectory, "holiday-calendar.json");
    }

    public string DataDirectory { get; }

    public string SettingsPath { get; }

    public string StatePath { get; }

    public string HolidayCalendarPath { get; }
}
