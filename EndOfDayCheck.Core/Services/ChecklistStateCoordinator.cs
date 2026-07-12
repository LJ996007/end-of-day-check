using System.Globalization;
using EndOfDayCheck.Core.Models;

namespace EndOfDayCheck.Core.Services;

public sealed class ChecklistStateCoordinator
{
    private const string DefaultGroupName = "下班";
    private const string DefaultGroupBadgeText = "班";

    private readonly HolidayCalendarService _holidayCalendarService;

    public ChecklistStateCoordinator(HolidayCalendarService holidayCalendarService)
    {
        _holidayCalendarService = holidayCalendarService ?? throw new ArgumentNullException(nameof(holidayCalendarService));
    }

    public static AppSettings CreateDefaultSettings()
    {
        var defaultGroup = CreateDefaultGroup(sortOrder: 0);
        return new AppSettings
        {
            LaunchAtLogin = true,
            AlwaysOnTop = true,
            WindowOpacity = 0.9,
            CompletedSectionExpanded = false,
            SelectedGroupId = defaultGroup.Id,
            Groups = [defaultGroup],
            TemplateItems = CreateDefaultTemplateItems(defaultGroup.Id)
        };
    }

    public static AppState CreateDefaultState()
    {
        return new AppState();
    }

    public bool EnsureTemplateIntegrity(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var changed = false;
        settings.WindowOpacity = Math.Clamp(settings.WindowOpacity, 0.45, 1.0);

        if (settings.Groups.Count == 0)
        {
            settings.Groups = [CreateDefaultGroup(sortOrder: 0)];
            changed = true;
        }

        var seenGroupIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < settings.Groups.Count; index++)
        {
            var group = settings.Groups[index];

            if (string.IsNullOrWhiteSpace(group.Id) || !seenGroupIds.Add(group.Id))
            {
                group.Id = Guid.NewGuid().ToString("N");
                seenGroupIds.Add(group.Id);
                changed = true;
            }

            var normalizedName = NormalizeGroupName(group.Name, index);
            if (!string.Equals(group.Name, normalizedName, StringComparison.Ordinal))
            {
                group.Name = normalizedName;
                changed = true;
            }

            var normalizedBadgeText = NormalizeBadgeText(group.BadgeText, group.Name);
            if (!string.Equals(group.BadgeText, normalizedBadgeText, StringComparison.Ordinal))
            {
                group.BadgeText = normalizedBadgeText;
                changed = true;
            }

            if (group.SortOrder != index)
            {
                group.SortOrder = index;
                changed = true;
            }
        }

        var firstGroupId = settings.Groups[0].Id;
        var validGroupIds = settings.Groups
            .Select(static group => group.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(settings.SelectedGroupId) || !validGroupIds.Contains(settings.SelectedGroupId))
        {
            settings.SelectedGroupId = firstGroupId;
            changed = true;
        }

        if (settings.TemplateItems.Count == 0)
        {
            settings.TemplateItems = CreateDefaultTemplateItems(firstGroupId);
            return true;
        }

        var seenItemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < settings.TemplateItems.Count; index++)
        {
            var item = settings.TemplateItems[index];

            if (string.IsNullOrWhiteSpace(item.Id) || !seenItemIds.Add(item.Id))
            {
                item.Id = Guid.NewGuid().ToString("N");
                seenItemIds.Add(item.Id);
                changed = true;
            }

            var normalizedTitle = item.Title.Trim();
            if (!string.Equals(item.Title, normalizedTitle, StringComparison.Ordinal))
            {
                item.Title = normalizedTitle;
                changed = true;
            }

            if (string.IsNullOrWhiteSpace(item.Title))
            {
                item.Title = $"未命名事项 {index + 1}";
                changed = true;
            }

            if (string.IsNullOrWhiteSpace(item.GroupId) || !validGroupIds.Contains(item.GroupId))
            {
                item.GroupId = firstGroupId;
                changed = true;
            }

            if (item.SortOrder != index)
            {
                item.SortOrder = index;
                changed = true;
            }
        }

        return changed;
    }

    public bool SyncStateWithTemplate(AppSettings settings, AppState state)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(state);

        state.ItemStates ??= new Dictionary<string, ChecklistItemProgress>(StringComparer.OrdinalIgnoreCase);
        state.GroupSuccessNotificationDates ??= new Dictionary<string, DateOnly>(StringComparer.OrdinalIgnoreCase);

        var changed = false;
        var validItemIds = settings.TemplateItems
            .Select(static item => item.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var templateItem in settings.TemplateItems)
        {
            if (!state.ItemStates.ContainsKey(templateItem.Id))
            {
                state.ItemStates[templateItem.Id] = new ChecklistItemProgress();
                changed = true;
            }
        }

        var staleItemIds = state.ItemStates.Keys.Where(id => !validItemIds.Contains(id)).ToList();
        foreach (var staleItemId in staleItemIds)
        {
            state.ItemStates.Remove(staleItemId);
            changed = true;
        }

        var validGroupIds = settings.Groups
            .Select(static group => group.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var staleGroupNotificationIds = state.GroupSuccessNotificationDates.Keys
            .Where(id => !validGroupIds.Contains(id))
            .ToList();

        foreach (var staleGroupNotificationId in staleGroupNotificationIds)
        {
            state.GroupSuccessNotificationDates.Remove(staleGroupNotificationId);
            changed = true;
        }

        if (state.GroupSuccessNotificationDates.Count == 0
            && state.LastSuccessNotificationDate.HasValue
            && !string.IsNullOrWhiteSpace(settings.SelectedGroupId)
            && validGroupIds.Contains(settings.SelectedGroupId))
        {
            state.GroupSuccessNotificationDates[settings.SelectedGroupId] = state.LastSuccessNotificationDate.Value;
            changed = true;
        }

        return changed;
    }

    public ResetDecision PrepareForToday(AppSettings settings, AppState state, HolidayCalendar calendar, DateOnly today)
    {
        var changed = EnsureTemplateIntegrity(settings);
        changed |= SyncStateWithTemplate(settings, state);

        var todayInfo = _holidayCalendarService.GetWorkdayInfo(calendar, today);
        var didReset = false;

        if (todayInfo.IsWorkday && state.LastResetDate != today)
        {
            foreach (var progress in state.ItemStates.Values)
            {
                progress.IsCompleted = false;
                progress.CompletedAt = null;
            }

            state.LastResetDate = today;
            state.LastSuccessNotificationDate = null;
            state.GroupSuccessNotificationDates.Clear();
            changed = true;
            didReset = true;
        }

        return new ResetDecision
        {
            TodayInfo = todayInfo,
            DidReset = didReset,
            StateChanged = changed
        };
    }

    public bool AreAllItemsCompleted(AppSettings settings, AppState state, string groupId)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        var targetItems = settings.TemplateItems
            .Where(item => string.Equals(item.GroupId, groupId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return targetItems.Count > 0
            && targetItems.All(item =>
                state.ItemStates.TryGetValue(item.Id, out var progress) && progress.IsCompleted);
    }

    public bool ShouldShowSuccessNotification(AppSettings settings, AppState state, WorkdayInfo workdayInfo, string groupId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        if (!workdayInfo.IsWorkday || !AreAllItemsCompleted(settings, state, groupId))
        {
            return false;
        }

        return !state.GroupSuccessNotificationDates.TryGetValue(groupId, out var lastShownDate)
            || lastShownDate != workdayInfo.Date;
    }

    public void MarkSuccessNotificationShown(AppState state, DateOnly date, string groupId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        state.GroupSuccessNotificationDates[groupId] = date;
        state.LastSuccessNotificationDate = date;
    }

    public bool MoveGroup(AppSettings settings, string groupId, int offset)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        if (offset == 0)
        {
            return false;
        }

        var orderedGroups = settings.Groups.OrderBy(group => group.SortOrder).ToList();
        var currentIndex = orderedGroups.FindIndex(group => string.Equals(group.Id, groupId, StringComparison.OrdinalIgnoreCase));
        if (currentIndex < 0)
        {
            return false;
        }

        var targetIndex = currentIndex + offset;
        if (targetIndex < 0 || targetIndex >= orderedGroups.Count)
        {
            return false;
        }

        var targetGroup = orderedGroups[currentIndex];
        orderedGroups.RemoveAt(currentIndex);
        orderedGroups.Insert(targetIndex, targetGroup);

        for (var index = 0; index < orderedGroups.Count; index++)
        {
            orderedGroups[index].SortOrder = index;
        }

        settings.Groups = orderedGroups;
        return true;
    }

    public bool TryDeleteGroup(AppSettings settings, AppState state, string groupId)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        var orderedGroups = settings.Groups.OrderBy(group => group.SortOrder).ToList();
        if (orderedGroups.Count <= 1)
        {
            return false;
        }

        var groupIndex = orderedGroups.FindIndex(group => string.Equals(group.Id, groupId, StringComparison.OrdinalIgnoreCase));
        if (groupIndex < 0)
        {
            return false;
        }

        var fallbackGroup = groupIndex < orderedGroups.Count - 1
            ? orderedGroups[groupIndex + 1]
            : orderedGroups[groupIndex - 1];

        var removedItemIds = settings.TemplateItems
            .Where(item => string.Equals(item.GroupId, groupId, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Id)
            .ToList();

        settings.TemplateItems.RemoveAll(item => string.Equals(item.GroupId, groupId, StringComparison.OrdinalIgnoreCase));
        for (var index = 0; index < settings.TemplateItems.Count; index++)
        {
            settings.TemplateItems[index].SortOrder = index;
        }

        settings.Groups.RemoveAll(group => string.Equals(group.Id, groupId, StringComparison.OrdinalIgnoreCase));
        for (var index = 0; index < settings.Groups.Count; index++)
        {
            settings.Groups[index].SortOrder = index;
        }

        foreach (var removedItemId in removedItemIds)
        {
            state.ItemStates.Remove(removedItemId);
        }

        state.GroupSuccessNotificationDates.Remove(groupId);

        if (string.Equals(settings.SelectedGroupId, groupId, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(settings.SelectedGroupId))
        {
            settings.SelectedGroupId = fallbackGroup.Id;
        }

        return true;
    }

    private static ChecklistGroup CreateDefaultGroup(int sortOrder)
    {
        return new ChecklistGroup
        {
            Name = DefaultGroupName,
            BadgeText = DefaultGroupBadgeText,
            SortOrder = sortOrder
        };
    }

    private static List<ChecklistTemplateItem> CreateDefaultTemplateItems(string groupId)
    {
        return
        [
            new ChecklistTemplateItem { Title = "更新工作记录 / 日报", GroupId = groupId, SortOrder = 0 },
            new ChecklistTemplateItem { Title = "回复重要消息", GroupId = groupId, SortOrder = 1 },
            new ChecklistTemplateItem { Title = "提交并同步代码 / 文件", GroupId = groupId, SortOrder = 2 },
            new ChecklistTemplateItem { Title = "整理明日优先事项", GroupId = groupId, SortOrder = 3 }
        ];
    }

    private static string NormalizeGroupName(string name, int index)
    {
        var normalizedName = name.Trim();
        return normalizedName.Length == 0 ? $"分组{index + 1}" : normalizedName;
    }

    private static string NormalizeBadgeText(string badgeText, string groupName)
    {
        var normalizedBadgeText = badgeText.Trim();
        if (normalizedBadgeText.Length == 0)
        {
            normalizedBadgeText = GetFirstTextElement(groupName);
        }

        if (normalizedBadgeText.Length == 0)
        {
            normalizedBadgeText = "组";
        }

        return GetFirstTextElement(normalizedBadgeText);
    }

    private static string GetFirstTextElement(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return StringInfo.GetNextTextElement(value.Trim());
    }
}
