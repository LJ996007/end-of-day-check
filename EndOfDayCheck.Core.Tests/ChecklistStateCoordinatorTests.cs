using EndOfDayCheck.Core.Models;
using EndOfDayCheck.Core.Services;

namespace EndOfDayCheck.Core.Tests;

public sealed class ChecklistStateCoordinatorTests
{
    private readonly HolidayCalendarService _holidayCalendarService = new();

    [Fact]
    public void PrepareForToday_ResetsCompletedItemsAndGroupNotifications_OnWorkday()
    {
        var coordinator = new ChecklistStateCoordinator(_holidayCalendarService);
        var settings = ChecklistStateCoordinator.CreateDefaultSettings();
        var state = ChecklistStateCoordinator.CreateDefaultState();
        state.LastResetDate = new DateOnly(2026, 3, 15);
        state.LastSuccessNotificationDate = new DateOnly(2026, 3, 15);
        state.GroupSuccessNotificationDates[settings.SelectedGroupId!] = new DateOnly(2026, 3, 15);
        state.ItemStates[settings.TemplateItems[0].Id] = new ChecklistItemProgress
        {
            IsCompleted = true,
            CompletedAt = new DateTimeOffset(2026, 3, 15, 18, 0, 0, TimeSpan.Zero)
        };

        var decision = coordinator.PrepareForToday(settings, state, Create2026Calendar(), new DateOnly(2026, 3, 16));

        Assert.True(decision.DidReset);
        Assert.True(decision.StateChanged);
        Assert.Equal(new DateOnly(2026, 3, 16), state.LastResetDate);
        Assert.Null(state.LastSuccessNotificationDate);
        Assert.Empty(state.GroupSuccessNotificationDates);
        Assert.All(state.ItemStates.Values, progress =>
        {
            Assert.False(progress.IsCompleted);
            Assert.Null(progress.CompletedAt);
        });
    }

    [Fact]
    public void PrepareForToday_DoesNotReset_OnNonWorkday()
    {
        var coordinator = new ChecklistStateCoordinator(_holidayCalendarService);
        var settings = ChecklistStateCoordinator.CreateDefaultSettings();
        var state = ChecklistStateCoordinator.CreateDefaultState();
        state.LastResetDate = new DateOnly(2026, 3, 6);
        state.ItemStates[settings.TemplateItems[0].Id] = new ChecklistItemProgress
        {
            IsCompleted = true,
            CompletedAt = new DateTimeOffset(2026, 3, 6, 18, 0, 0, TimeSpan.Zero)
        };

        var decision = coordinator.PrepareForToday(settings, state, Create2026Calendar(), new DateOnly(2026, 3, 8));

        Assert.False(decision.DidReset);
        Assert.False(decision.TodayInfo.IsWorkday);
        Assert.Equal(new DateOnly(2026, 3, 6), state.LastResetDate);
        Assert.True(state.ItemStates[settings.TemplateItems[0].Id].IsCompleted);
    }

    [Fact]
    public void SyncStateWithTemplate_MigratesLegacySettingsIntoDefaultGroup()
    {
        var coordinator = new ChecklistStateCoordinator(_holidayCalendarService);
        var settings = new AppSettings
        {
            TemplateItems =
            [
                new ChecklistTemplateItem { Id = "task-a", Title = "A", SortOrder = 0 },
                new ChecklistTemplateItem { Id = "task-b", Title = "B", SortOrder = 1 }
            ]
        };

        var changed = coordinator.EnsureTemplateIntegrity(settings);

        Assert.True(changed);
        Assert.Single(settings.Groups);
        Assert.Equal("下班", settings.Groups[0].Name);
        Assert.Equal("班", settings.Groups[0].BadgeText);
        Assert.Equal(settings.Groups[0].Id, settings.SelectedGroupId);
        Assert.All(settings.TemplateItems, item => Assert.Equal(settings.Groups[0].Id, item.GroupId));
    }

    [Fact]
    public void SyncStateWithTemplate_AddsMissingAndRemovesStaleEntries()
    {
        var coordinator = new ChecklistStateCoordinator(_holidayCalendarService);
        var settings = ChecklistStateCoordinator.CreateDefaultSettings();
        var state = ChecklistStateCoordinator.CreateDefaultState();
        state.ItemStates["stale"] = new ChecklistItemProgress { IsCompleted = true };
        state.GroupSuccessNotificationDates["stale-group"] = new DateOnly(2026, 4, 22);

        var changed = coordinator.SyncStateWithTemplate(settings, state);

        Assert.True(changed);
        Assert.DoesNotContain("stale", state.ItemStates.Keys);
        Assert.DoesNotContain("stale-group", state.GroupSuccessNotificationDates.Keys);
        Assert.All(settings.TemplateItems, item => Assert.Contains(item.Id, state.ItemStates.Keys));
    }

    [Fact]
    public void ShouldShowSuccessNotification_IsScopedPerGroup()
    {
        var coordinator = new ChecklistStateCoordinator(_holidayCalendarService);
        var settings = ChecklistStateCoordinator.CreateDefaultSettings();
        var secondGroup = new ChecklistGroup
        {
            Id = "group-2",
            Name = "评标",
            BadgeText = "评",
            SortOrder = 1
        };
        settings.Groups.Add(secondGroup);
        settings.TemplateItems.Add(new ChecklistTemplateItem
        {
            Id = "task-2",
            Title = "评标检查",
            GroupId = secondGroup.Id,
            SortOrder = settings.TemplateItems.Count
        });

        var state = ChecklistStateCoordinator.CreateDefaultState();
        foreach (var item in settings.TemplateItems.Where(item => item.GroupId == settings.SelectedGroupId))
        {
            state.ItemStates[item.Id] = new ChecklistItemProgress { IsCompleted = true };
        }

        state.ItemStates["task-2"] = new ChecklistItemProgress { IsCompleted = true };

        var workdayInfo = _holidayCalendarService.GetWorkdayInfo(Create2026Calendar(), new DateOnly(2026, 3, 17));

        Assert.True(coordinator.ShouldShowSuccessNotification(settings, state, workdayInfo, settings.SelectedGroupId!));

        coordinator.MarkSuccessNotificationShown(state, workdayInfo.Date, settings.SelectedGroupId!);

        Assert.False(coordinator.ShouldShowSuccessNotification(settings, state, workdayInfo, settings.SelectedGroupId!));
        Assert.True(coordinator.ShouldShowSuccessNotification(settings, state, workdayInfo, secondGroup.Id));
    }

    [Fact]
    public void TryDeleteGroup_RemovesTasksAndFallsBackSelection()
    {
        var coordinator = new ChecklistStateCoordinator(_holidayCalendarService);
        var settings = ChecklistStateCoordinator.CreateDefaultSettings();
        var secondGroup = new ChecklistGroup
        {
            Id = "group-2",
            Name = "文件",
            BadgeText = "文",
            SortOrder = 1
        };
        settings.Groups.Add(secondGroup);
        settings.SelectedGroupId = settings.Groups[0].Id;
        settings.TemplateItems.Add(new ChecklistTemplateItem
        {
            Id = "task-2",
            Title = "文档检查",
            GroupId = secondGroup.Id,
            SortOrder = settings.TemplateItems.Count
        });

        var state = ChecklistStateCoordinator.CreateDefaultState();
        state.ItemStates["task-2"] = new ChecklistItemProgress { IsCompleted = true };

        var deleted = coordinator.TryDeleteGroup(settings, state, settings.Groups[0].Id);

        Assert.True(deleted);
        Assert.Single(settings.Groups);
        Assert.Equal(secondGroup.Id, settings.SelectedGroupId);
        Assert.All(settings.TemplateItems, item => Assert.Equal(secondGroup.Id, item.GroupId));
        Assert.DoesNotContain(settings.Groups[0].Id, state.GroupSuccessNotificationDates.Keys);
    }

    private static HolidayCalendar Create2026Calendar()
    {
        return new HolidayCalendar
        {
            Overrides =
            [
                new HolidayOverride { Date = new DateOnly(2026, 1, 1), IsWorkday = false, Name = "元旦" }
            ]
        };
    }
}
