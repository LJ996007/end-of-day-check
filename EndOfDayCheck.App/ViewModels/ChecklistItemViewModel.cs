using EndOfDayCheck.App.Infrastructure;

namespace EndOfDayCheck.App.ViewModels;

public sealed class ChecklistItemViewModel : ObservableObject
{
    private readonly Action<ChecklistItemViewModel, bool> _completionChanged;
    private readonly Action<ChecklistItemViewModel, string> _rename;
    private readonly Action<ChecklistItemViewModel> _delete;

    private bool _isCompleted;
    private bool _isEditing;
    private string _draftTitle;
    private bool _suppressCompletionCallback;

    public ChecklistItemViewModel(
        string id,
        string title,
        int sortOrder,
        bool isCompleted,
        Action<ChecklistItemViewModel, bool> completionChanged,
        Action<ChecklistItemViewModel, string> rename,
        Action<ChecklistItemViewModel> delete)
    {
        Id = id;
        Title = title;
        SortOrder = sortOrder;
        _draftTitle = title;
        _isCompleted = isCompleted;
        _completionChanged = completionChanged ?? throw new ArgumentNullException(nameof(completionChanged));
        _rename = rename ?? throw new ArgumentNullException(nameof(rename));
        _delete = delete ?? throw new ArgumentNullException(nameof(delete));

        BeginEditCommand = new RelayCommand(BeginEdit);
        SaveEditCommand = new RelayCommand(SaveEdit, () => !string.IsNullOrWhiteSpace(DraftTitle));
        CancelEditCommand = new RelayCommand(CancelEdit);
        DeleteCommand = new RelayCommand(() => _delete(this));
    }

    public string Id { get; }

    public int SortOrder { get; }

    public string Title { get; private set; }

    public string DraftTitle
    {
        get => _draftTitle;
        set
        {
            if (SetProperty(ref _draftTitle, value))
            {
                SaveEditCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool IsCompleted
    {
        get => _isCompleted;
        set
        {
            if (!SetProperty(ref _isCompleted, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CompletionHint));

            if (!_suppressCompletionCallback)
            {
                _completionChanged(this, value);
            }
        }
    }

    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (SetProperty(ref _isEditing, value))
            {
                OnPropertyChanged(nameof(IsDisplayMode));
            }
        }
    }

    public bool IsDisplayMode => !IsEditing;

    public string CompletionHint => IsCompleted ? "撤销完成" : "标记完成";

    public RelayCommand BeginEditCommand { get; }

    public RelayCommand SaveEditCommand { get; }

    public RelayCommand CancelEditCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public void SetCompletedSilently(bool isCompleted)
    {
        _suppressCompletionCallback = true;
        try
        {
            IsCompleted = isCompleted;
        }
        finally
        {
            _suppressCompletionCallback = false;
        }
    }

    private void BeginEdit()
    {
        DraftTitle = Title;
        IsEditing = true;
    }

    private void SaveEdit()
    {
        var normalizedTitle = DraftTitle.Trim();
        if (normalizedTitle.Length == 0)
        {
            DraftTitle = Title;
            IsEditing = false;
            return;
        }

        _rename(this, normalizedTitle);
        IsEditing = false;
    }

    private void CancelEdit()
    {
        DraftTitle = Title;
        IsEditing = false;
    }
}
