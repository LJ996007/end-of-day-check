using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using EndOfDayCheck.App.Infrastructure;
using EndOfDayCheck.Core.Models;
using EndOfDayCheck.Core.Services;

namespace EndOfDayCheck.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private static readonly CultureInfo ChineseCulture = CultureInfo.GetCultureInfo("zh-CN");

    private readonly FileBackedAppRepository _repository;
    private readonly ChecklistStateCoordinator _stateCoordinator;
    private readonly HolidayCalendarService _holidayCalendarService;
    private readonly IClock _clock;
    private readonly AutostartService _autostartService;

    private readonly AppSettings _settings;
    private readonly AppState _state;
    private HolidayCalendar _calendar;
    private WorkdayInfo _todayInfo = new()
    {
        Date = DateOnly.FromDateTime(DateTime.Today),
        IsWorkday = true,
        UsedFallback = false,
        Title = "工作日",
        Detail = "常规工作日"
    };

    private ChecklistGroupViewModel? _selectedGroup;
    private string _newItemTitle = string.Empty;
    private string _newGroupName = string.Empty;
    private string _newGroupBadgeText = string.Empty;
    private IReadOnlyList<int> _pendingHolidayWarningYears = [];

    public MainViewModel(
        FileBackedAppRepository repository,
        ChecklistStateCoordinator stateCoordinator,
        HolidayCalendarService holidayCalendarService,
        IClock clock,
        AutostartService autostartService)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _stateCoordinator = stateCoordinator ?? throw new ArgumentNullException(nameof(stateCoordinator));
        _holidayCalendarService = holidayCalendarService ?? throw new ArgumentNullException(nameof(holidayCalendarService));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _autostartService = autostartService ?? throw new ArgumentNullException(nameof(autostartService));

        _settings = _repository.LoadSettings();
        _state = _repository.LoadState(_settings);
        _calendar = _repository.LoadHolidayCalendar();

        Groups = [];
        ActiveItems = [];
        CompletedItems = [];

        AddItemCommand = new RelayCommand(AddItem, () => !string.IsNullOrWhiteSpace(NewItemTitle) && SelectedGroup is not null);
        ToggleCompletedSectionCommand = new RelayCommand(() => CompletedSectionExpanded = !CompletedSectionExpanded);
        OpenSettingsCommand = new RelayCommand(() => SettingsRequested?.Invoke(this, EventArgs.Empty));
        HideWindowCommand = new RelayCommand(() => HideWindowRequested?.Invoke(this, EventArgs.Empty));
        AcknowledgeHolidayWarningCommand = new RelayCommand(AcknowledgeHolidayWarnings, () => HasSettingsWarning);
        ReloadHolidayCalendarCommand = new RelayCommand(ReloadHolidayCalendar);
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        AddGroupCommand = new RelayCommand(AddGroup, () => CanAddGroup);

        _autostartService.TrySetEnabled(_settings.LaunchAtLogin, out _);
        RefreshForCurrentTime(force: true);
    }

    public event EventHandler? SettingsRequested;

    public event EventHandler? HideWindowRequested;

    public event EventHandler<NotificationRequestedEventArgs>? NotificationRequested;

    public ObservableCollection<ChecklistGroupViewModel> Groups { get; }

    public ObservableCollection<ChecklistItemViewModel> ActiveItems { get; }

    public ObservableCollection<ChecklistItemViewModel> CompletedItems { get; }

    public RelayCommand AddItemCommand { get; }

    public RelayCommand ToggleCompletedSectionCommand { get; }

    public RelayCommand OpenSettingsCommand { get; }

    public RelayCommand HideWindowCommand { get; }

    public RelayCommand AcknowledgeHolidayWarningCommand { get; }

    public RelayCommand ReloadHolidayCalendarCommand { get; }

    public RelayCommand OpenDataFolderCommand { get; }

    public RelayCommand AddGroupCommand { get; }

    public ChecklistGroupViewModel? SelectedGroup
    {
        get => _selectedGroup;
        private set
        {
            if (ReferenceEquals(_selectedGroup, value))
            {
                return;
            }

            _selectedGroup = value;
            OnPropertyChanged(nameof(SelectedGroup));
            OnPropertyChanged(nameof(SelectedGroupName));
            AddItemCommand.NotifyCanExecuteChanged();
        }
    }

    public string SelectedGroupName => SelectedGroup?.Name ?? string.Empty;

    public string NewItemTitle
    {
        get => _newItemTitle;
        set
        {
            if (SetProperty(ref _newItemTitle, value))
            {
                AddItemCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string NewGroupName
    {
        get => _newGroupName;
        set
        {
            if (SetProperty(ref _newGroupName, value))
            {
                AddGroupCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(CanAddGroup));
            }
        }
    }

    public string NewGroupBadgeText
    {
        get => _newGroupBadgeText;
        set
        {
            if (SetProperty(ref _newGroupBadgeText, value))
            {
                AddGroupCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(CanAddGroup));
                OnPropertyChanged(nameof(NewGroupBadgePreview));
            }
        }
    }

    public bool CanAddGroup =>
        !string.IsNullOrWhiteSpace(NewGroupName)
        && !string.IsNullOrWhiteSpace(NewGroupBadgeText);

    public string NewGroupBadgePreview => string.IsNullOrWhiteSpace(NewGroupBadgeText) ? "+" : NewGroupBadgeText.Trim();

    public bool LaunchAtLogin
    {
        get => _settings.LaunchAtLogin;
        set
        {
            if (_settings.LaunchAtLogin == value)
            {
                return;
            }

            if (!_autostartService.TrySetEnabled(value, out var error))
            {
                RaiseNotification("开机自启设置失败", error ?? "请以当前用户身份重新尝试。");
                OnPropertyChanged(nameof(LaunchAtLogin));
                return;
            }

            _settings.LaunchAtLogin = value;
            PersistSettings();
            OnPropertyChanged(nameof(LaunchAtLogin));
        }
    }

    public bool AlwaysOnTop
    {
        get => _settings.AlwaysOnTop;
        set
        {
            if (_settings.AlwaysOnTop == value)
            {
                return;
            }

            _settings.AlwaysOnTop = value;
            PersistSettings();
            OnPropertyChanged(nameof(AlwaysOnTop));
        }
    }

    public double WindowOpacity
    {
        get => _settings.WindowOpacity;
        set
        {
            var clamped = Math.Clamp(value, 0.45, 1.0);
            if (Math.Abs(_settings.WindowOpacity - clamped) < 0.001)
            {
                return;
            }

            _settings.WindowOpacity = clamped;
            PersistSettings();
            OnPropertyChanged(nameof(WindowOpacity));
            OnPropertyChanged(nameof(WindowOpacityLabel));
        }
    }

    public string WindowOpacityLabel => $"{WindowOpacity:P0}";

    public bool CompletedSectionExpanded
    {
        get => _settings.CompletedSectionExpanded;
        set
        {
            if (_settings.CompletedSectionExpanded == value)
            {
                return;
            }

            _settings.CompletedSectionExpanded = value;
            PersistSettings();
            OnPropertyChanged(nameof(CompletedSectionExpanded));
            OnPropertyChanged(nameof(ShowCompletedList));
            OnPropertyChanged(nameof(CompletedSectionTitle));
        }
    }

    public string TodayLabel => _todayInfo.Date.ToDateTime(TimeOnly.MinValue).ToString("yyyy年M月d日 dddd", ChineseCulture);

    public string StatusTitle => _todayInfo.Title;

    public string StatusDetail => _todayInfo.Detail;

    public bool IsTodayWorkday => _todayInfo.IsWorkday;

    public bool ShowNonWorkdayHint => !IsTodayWorkday;

    public bool HasItems => ActiveItems.Count + CompletedItems.Count > 0;

    public bool HasNoItems => !HasItems;

    public bool HasCompletedItems => CompletedItems.Count > 0;

    public bool ShowCompletedList => HasCompletedItems && CompletedSectionExpanded;

    public string CompletedSectionTitle =>
        $"{(CompletedSectionExpanded ? "收起" : "展开")} 已完成 ({CompletedItems.Count})";

    public bool ShowSuccessBanner =>
        IsTodayWorkday
        && SelectedGroup is not null
        && _stateCoordinator.AreAllItemsCompleted(_settings, _state, SelectedGroup.Id);

    public string EmptyStateText =>
        SelectedGroup is null
            ? "先创建一个分组"
            : $"{SelectedGroup.Name} 还没有 check";

    public bool HasSettingsWarning => _pendingHolidayWarningYears.Count > 0;

    public string SettingsWarningText =>
        HasSettingsWarning
            ? $"当前内置节假日文件缺少 {string.Join("、", _pendingHolidayWarningYears)} 年数据，程序会暂时按周一到周五回退判断。"
            : string.Empty;

    public string DataDirectory => _repository.Layout.DataDirectory;

    public string HolidayCalendarPath => _repository.Layout.HolidayCalendarPath;

    public bool TryGetSavedWindowPosition(out double left, out double top)
    {
        left = _settings.WindowLeft ?? 0;
        top = _settings.WindowTop ?? 0;
        return _settings.WindowLeft.HasValue && _settings.WindowTop.HasValue;
    }

    public bool TryGetSavedWindowSize(out double width, out double height)
    {
        width = _settings.WindowWidth ?? 0;
        height = _settings.WindowHeight ?? 0;
        return _settings.WindowWidth.HasValue && _settings.WindowHeight.HasValue;
    }

    public void RecordWindowBounds(double left, double top, double width, double height)
    {
        if (Math.Abs((_settings.WindowLeft ?? double.NaN) - left) < 0.5
            && Math.Abs((_settings.WindowTop ?? double.NaN) - top) < 0.5)
        {
            if (Math.Abs((_settings.WindowWidth ?? double.NaN) - width) < 0.5
                && Math.Abs((_settings.WindowHeight ?? double.NaN) - height) < 0.5)
            {
                return;
            }
        }

        _settings.WindowLeft = left;
        _settings.WindowTop = top;
        _settings.WindowWidth = width;
        _settings.WindowHeight = height;
        PersistSettings();
    }

    public void RefreshForCurrentTime(bool force = false)
    {
        var today = DateOnly.FromDateTime(_clock.Now.LocalDateTime.Date);
        if (!force && today == _todayInfo.Date)
        {
            return;
        }

        var decision = _stateCoordinator.PrepareForToday(_settings, _state, _calendar, today);
        _todayInfo = decision.TodayInfo;

        if (decision.StateChanged)
        {
            PersistAll();
        }

        RefreshPendingHolidayWarnings();
        RebuildGroupCollection();
        RebuildChecklistCollections();
        RaiseStatePropertiesChanged();
        TryEmitSuccessNotification();
    }

    private void AddItem()
    {
        if (SelectedGroup is null)
        {
            return;
        }

        var normalizedTitle = NewItemTitle.Trim();
        if (normalizedTitle.Length == 0)
        {
            return;
        }

        var templateItem = new ChecklistTemplateItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = normalizedTitle,
            GroupId = SelectedGroup.Id,
            SortOrder = _settings.TemplateItems.Count
        };

        _settings.TemplateItems.Add(templateItem);
        _state.ItemStates[templateItem.Id] = new ChecklistItemProgress();

        NewItemTitle = string.Empty;
        PersistAll();
        RebuildChecklistCollections();
        RaiseStatePropertiesChanged();
    }

    private void AddGroup()
    {
        var normalizedName = NewGroupName.Trim();
        var normalizedBadgeText = NewGroupBadgeText.Trim();
        if (normalizedName.Length == 0 || normalizedBadgeText.Length == 0)
        {
            return;
        }

        var group = new ChecklistGroup
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = normalizedName,
            BadgeText = normalizedBadgeText,
            SortOrder = _settings.Groups.Count
        };

        _settings.Groups.Add(group);
        _settings.SelectedGroupId = group.Id;
        _stateCoordinator.EnsureTemplateIntegrity(_settings);

        NewGroupName = string.Empty;
        NewGroupBadgeText = string.Empty;

        PersistSettings();
        RebuildGroupCollection();
        RebuildChecklistCollections();
        RaiseStatePropertiesChanged();
    }

    private void RenameItem(ChecklistItemViewModel item, string title)
    {
        var templateItem = _settings.TemplateItems.FirstOrDefault(template => template.Id == item.Id);
        if (templateItem is null || string.Equals(templateItem.Title, title, StringComparison.Ordinal))
        {
            return;
        }

        templateItem.Title = title;
        PersistSettings();
        RebuildChecklistCollections();
        RaiseStatePropertiesChanged();
    }

    private void DeleteItem(ChecklistItemViewModel item)
    {
        var templateItem = _settings.TemplateItems.FirstOrDefault(template => template.Id == item.Id);
        if (templateItem is null)
        {
            return;
        }

        _settings.TemplateItems.Remove(templateItem);
        for (var index = 0; index < _settings.TemplateItems.Count; index++)
        {
            _settings.TemplateItems[index].SortOrder = index;
        }

        _state.ItemStates.Remove(item.Id);
        PersistAll();
        RebuildChecklistCollections();
        RaiseStatePropertiesChanged();
    }

    private void ToggleItemCompletion(ChecklistItemViewModel item, bool isCompleted)
    {
        if (!_state.ItemStates.TryGetValue(item.Id, out var progress))
        {
            progress = new ChecklistItemProgress();
            _state.ItemStates[item.Id] = progress;
        }

        progress.IsCompleted = isCompleted;
        progress.CompletedAt = isCompleted ? _clock.Now : null;
        _repository.SaveState(_state);

        RebuildChecklistCollections();
        RaiseStatePropertiesChanged();
        TryEmitSuccessNotification();
    }

    private void SelectGroup(ChecklistGroupViewModel group)
    {
        if (string.Equals(_settings.SelectedGroupId, group.Id, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _settings.SelectedGroupId = group.Id;
        PersistSettings();
        UpdateSelectedGroup(group.Id);
        RebuildChecklistCollections();
        RaiseStatePropertiesChanged();
        TryEmitSuccessNotification();
    }

    private void SaveGroupChanges(ChecklistGroupViewModel group, string name, string badgeText)
    {
        var targetGroup = _settings.Groups.FirstOrDefault(item => item.Id == group.Id);
        if (targetGroup is null)
        {
            return;
        }

        targetGroup.Name = name;
        targetGroup.BadgeText = badgeText;
        _stateCoordinator.EnsureTemplateIntegrity(_settings);

        PersistSettings();
        RebuildGroupCollection();
        RaiseStatePropertiesChanged();
    }

    private void MoveGroupUp(ChecklistGroupViewModel group)
    {
        if (_stateCoordinator.MoveGroup(_settings, group.Id, offset: -1))
        {
            PersistSettings();
            RebuildGroupCollection();
            RaiseStatePropertiesChanged();
        }
    }

    private void MoveGroupDown(ChecklistGroupViewModel group)
    {
        if (_stateCoordinator.MoveGroup(_settings, group.Id, offset: 1))
        {
            PersistSettings();
            RebuildGroupCollection();
            RaiseStatePropertiesChanged();
        }
    }

    private void DeleteGroup(ChecklistGroupViewModel group)
    {
        if (!_stateCoordinator.TryDeleteGroup(_settings, _state, group.Id))
        {
            RaiseNotification("无法删除分组", "至少保留一个分组。");
            return;
        }

        PersistAll();
        RebuildGroupCollection();
        RebuildChecklistCollections();
        RaiseStatePropertiesChanged();
        TryEmitSuccessNotification();
    }

    private void ReloadHolidayCalendar()
    {
        _calendar = _repository.LoadHolidayCalendar();
        RefreshForCurrentTime(force: true);
        RaiseNotification("节假日配置已刷新", "已重新读取 holiday-calendar.json。");
    }

    private void AcknowledgeHolidayWarnings()
    {
        if (!HasSettingsWarning)
        {
            return;
        }

        foreach (var year in _pendingHolidayWarningYears)
        {
            if (!_settings.AcknowledgedMissingHolidayYears.Contains(year))
            {
                _settings.AcknowledgedMissingHolidayYears.Add(year);
            }
        }

        PersistSettings();
        RefreshPendingHolidayWarnings();
        RaiseStatePropertiesChanged();
    }

    private void OpenDataFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _repository.Layout.DataDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            RaiseNotification("打开数据目录失败", ex.Message);
        }
    }

    private void RefreshPendingHolidayWarnings()
    {
        var targetYears = new[] { _todayInfo.Date.Year, _todayInfo.Date.Year + 1 };
        var missingYears = _holidayCalendarService
            .GetMissingYears(_calendar, targetYears)
            .Except(_settings.AcknowledgedMissingHolidayYears)
            .ToList();

        _pendingHolidayWarningYears = missingYears;
    }

    private void RebuildGroupCollection()
    {
        Groups.Clear();

        var orderedGroups = _settings.Groups.OrderBy(group => group.SortOrder).ToList();
        for (var index = 0; index < orderedGroups.Count; index++)
        {
            var group = orderedGroups[index];
            Groups.Add(new ChecklistGroupViewModel(
                group.Id,
                group.Name,
                group.BadgeText,
                isSelected: string.Equals(group.Id, _settings.SelectedGroupId, StringComparison.OrdinalIgnoreCase),
                canMoveUp: index > 0,
                canMoveDown: index < orderedGroups.Count - 1,
                canDelete: orderedGroups.Count > 1,
                select: SelectGroup,
                saveChanges: SaveGroupChanges,
                moveUp: MoveGroupUp,
                moveDown: MoveGroupDown,
                delete: DeleteGroup));
        }

        UpdateSelectedGroup(_settings.SelectedGroupId);
        AddItemCommand.NotifyCanExecuteChanged();
    }

    private void RebuildChecklistCollections()
    {
        ActiveItems.Clear();
        CompletedItems.Clear();

        if (SelectedGroup is null)
        {
            return;
        }

        foreach (var templateItem in _settings.TemplateItems
                     .Where(item => string.Equals(item.GroupId, SelectedGroup.Id, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(item => item.SortOrder))
        {
            if (!_state.ItemStates.TryGetValue(templateItem.Id, out var progress))
            {
                progress = new ChecklistItemProgress();
                _state.ItemStates[templateItem.Id] = progress;
            }

            var viewModel = new ChecklistItemViewModel(
                templateItem.Id,
                templateItem.Title,
                templateItem.SortOrder,
                progress.IsCompleted,
                ToggleItemCompletion,
                RenameItem,
                DeleteItem);

            if (progress.IsCompleted)
            {
                CompletedItems.Add(viewModel);
            }
            else
            {
                ActiveItems.Add(viewModel);
            }
        }
    }

    private void TryEmitSuccessNotification()
    {
        if (SelectedGroup is null)
        {
            return;
        }

        if (!_stateCoordinator.ShouldShowSuccessNotification(_settings, _state, _todayInfo, SelectedGroup.Id))
        {
            return;
        }

        _stateCoordinator.MarkSuccessNotificationShown(_state, _todayInfo.Date, SelectedGroup.Id);
        _repository.SaveState(_state);
        RaiseNotification("下班前 Check", $"{SelectedGroup.Name} 已全部完成，可以下班啦。");
        OnPropertyChanged(nameof(ShowSuccessBanner));
    }

    private void UpdateSelectedGroup(string? groupId)
    {
        ChecklistGroupViewModel? selected = null;
        foreach (var group in Groups)
        {
            var isSelected = !string.IsNullOrWhiteSpace(groupId)
                && string.Equals(group.Id, groupId, StringComparison.OrdinalIgnoreCase);

            group.IsSelected = isSelected;
            if (isSelected)
            {
                selected = group;
            }
        }

        if (selected is null)
        {
            selected = Groups.FirstOrDefault();
            if (selected is not null)
            {
                selected.IsSelected = true;
                _settings.SelectedGroupId = selected.Id;
                PersistSettings();
            }
        }

        SelectedGroup = selected;
    }

    private void RaiseNotification(string title, string message)
    {
        NotificationRequested?.Invoke(this, new NotificationRequestedEventArgs
        {
            Title = title,
            Message = message
        });
    }

    private void PersistSettings()
    {
        _repository.SaveSettings(_settings);
    }

    private void PersistAll()
    {
        _repository.SaveSettings(_settings);
        _repository.SaveState(_state);
    }

    private void RaiseStatePropertiesChanged()
    {
        AcknowledgeHolidayWarningCommand.NotifyCanExecuteChanged();
        AddItemCommand.NotifyCanExecuteChanged();
        AddGroupCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(
            nameof(SelectedGroup),
            nameof(SelectedGroupName),
            nameof(TodayLabel),
            nameof(StatusTitle),
            nameof(StatusDetail),
            nameof(IsTodayWorkday),
            nameof(ShowNonWorkdayHint),
            nameof(HasItems),
            nameof(HasNoItems),
            nameof(HasCompletedItems),
            nameof(ShowCompletedList),
            nameof(CompletedSectionTitle),
            nameof(ShowSuccessBanner),
            nameof(EmptyStateText),
            nameof(HasSettingsWarning),
            nameof(SettingsWarningText),
            nameof(WindowOpacityLabel),
            nameof(CanAddGroup),
            nameof(NewGroupBadgePreview));
    }
}
