using System.Text;
using EndOfDayCheck.Core.Models;
using EndOfDayCheck.Core.Services;

namespace EndOfDayCheck.Core.Tests;

public sealed class FileBackedAppRepositoryTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "EndOfDayCheck.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void LoadSettings_CreatesDefaultFiles_WhenMissing()
    {
        Directory.CreateDirectory(_tempDirectory);
        var repository = CreateRepository();

        var settings = repository.LoadSettings();
        var state = repository.LoadState(settings);

        Assert.True(File.Exists(Path.Combine(_tempDirectory, "settings.json")));
        Assert.True(File.Exists(Path.Combine(_tempDirectory, "state.json")));
        Assert.NotEmpty(settings.Groups);
        Assert.NotEmpty(settings.TemplateItems);
        Assert.All(settings.TemplateItems, item => Assert.Equal(settings.Groups[0].Id, item.GroupId));
        Assert.Equal(settings.TemplateItems.Count, state.ItemStates.Count);
    }

    [Fact]
    public void LoadSettings_MigratesLegacySettingsWithoutGroups()
    {
        Directory.CreateDirectory(_tempDirectory);
        File.WriteAllText(
            Path.Combine(_tempDirectory, "settings.json"),
            """
            {
              "launchAtLogin": true,
              "alwaysOnTop": true,
              "windowOpacity": 0.9,
              "templateItems": [
                { "id": "legacy-task", "title": "旧任务", "sortOrder": 0 }
              ]
            }
            """,
            Encoding.UTF8);

        var repository = CreateRepository();

        var settings = repository.LoadSettings();

        Assert.Single(settings.Groups);
        Assert.Equal(settings.Groups[0].Id, settings.SelectedGroupId);
        Assert.Equal(settings.Groups[0].Id, settings.TemplateItems[0].GroupId);
    }

    [Fact]
    public void SaveSettings_AndReload_PreservesWindowBounds()
    {
        Directory.CreateDirectory(_tempDirectory);
        var repository = CreateRepository();
        var settings = repository.LoadSettings();

        settings.WindowLeft = 112;
        settings.WindowTop = 84;
        settings.WindowWidth = 368;
        settings.WindowHeight = 544;
        repository.SaveSettings(settings);

        var reloaded = repository.LoadSettings();

        Assert.Equal(112, reloaded.WindowLeft);
        Assert.Equal(84, reloaded.WindowTop);
        Assert.Equal(368, reloaded.WindowWidth);
        Assert.Equal(544, reloaded.WindowHeight);
    }

    [Fact]
    public void SaveState_AndReload_PreservesCompletionStatus()
    {
        Directory.CreateDirectory(_tempDirectory);
        var repository = CreateRepository();
        var settings = repository.LoadSettings();
        var state = repository.LoadState(settings);
        var firstId = settings.TemplateItems[0].Id;

        state.ItemStates[firstId].IsCompleted = true;
        state.ItemStates[firstId].CompletedAt = new DateTimeOffset(2026, 4, 22, 18, 30, 0, TimeSpan.Zero);
        state.LastResetDate = new DateOnly(2026, 4, 22);
        repository.SaveState(state);

        var reloaded = repository.LoadState(settings);

        Assert.True(reloaded.ItemStates[firstId].IsCompleted);
        Assert.Equal(new DateOnly(2026, 4, 22), reloaded.LastResetDate);
        Assert.Equal(new DateTimeOffset(2026, 4, 22, 18, 30, 0, TimeSpan.Zero), reloaded.ItemStates[firstId].CompletedAt);
    }

    [Fact]
    public void LoadState_RecreatesFile_WhenJsonIsCorrupted()
    {
        Directory.CreateDirectory(_tempDirectory);
        var repository = CreateRepository();
        var settings = repository.LoadSettings();

        File.WriteAllText(Path.Combine(_tempDirectory, "state.json"), "{ not-valid-json", Encoding.UTF8);

        var state = repository.LoadState(settings);
        var corruptBackups = Directory.GetFiles(_tempDirectory, "state.json.corrupt-*");

        Assert.NotEmpty(corruptBackups);
        Assert.Equal(settings.TemplateItems.Count, state.ItemStates.Count);
    }

    [Fact]
    public void LoadHolidayCalendar_SeedsBundledFile_WhenMissing()
    {
        Directory.CreateDirectory(_tempDirectory);
        var bundledCalendarPath = Path.Combine(_tempDirectory, "bundled-holiday-calendar.json");
        File.WriteAllText(
            bundledCalendarPath,
            """
            {
              "schemaVersion": 1,
              "region": "CN",
              "source": "test",
              "overrides": [
                { "date": "2026-01-01", "isWorkday": false, "name": "元旦" }
              ]
            }
            """,
            Encoding.UTF8);

        var repository = CreateRepository(bundledCalendarPath);

        var calendar = repository.LoadHolidayCalendar();

        Assert.Single(calendar.Overrides);
        Assert.True(File.Exists(Path.Combine(_tempDirectory, "holiday-calendar.json")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private FileBackedAppRepository CreateRepository(string? bundledCalendarPath = null)
    {
        var holidayService = new HolidayCalendarService();
        var coordinator = new ChecklistStateCoordinator(holidayService);
        return new FileBackedAppRepository(new AppFileLayout(_tempDirectory), coordinator, bundledCalendarPath);
    }
}
