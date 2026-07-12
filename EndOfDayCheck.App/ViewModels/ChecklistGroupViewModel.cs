using EndOfDayCheck.App.Infrastructure;

namespace EndOfDayCheck.App.ViewModels;

public sealed class ChecklistGroupViewModel : ObservableObject
{
    private readonly Action<ChecklistGroupViewModel> _select;
    private readonly Action<ChecklistGroupViewModel, string, string> _saveChanges;
    private readonly Action<ChecklistGroupViewModel> _moveUp;
    private readonly Action<ChecklistGroupViewModel> _moveDown;
    private readonly Action<ChecklistGroupViewModel> _delete;

    private string _name;
    private string _badgeText;
    private string _draftName;
    private string _draftBadgeText;
    private bool _isSelected;
    private bool _canMoveUp;
    private bool _canMoveDown;
    private bool _canDelete;

    public ChecklistGroupViewModel(
        string id,
        string name,
        string badgeText,
        bool isSelected,
        bool canMoveUp,
        bool canMoveDown,
        bool canDelete,
        Action<ChecklistGroupViewModel> select,
        Action<ChecklistGroupViewModel, string, string> saveChanges,
        Action<ChecklistGroupViewModel> moveUp,
        Action<ChecklistGroupViewModel> moveDown,
        Action<ChecklistGroupViewModel> delete)
    {
        Id = id;
        _name = name;
        _badgeText = badgeText;
        _draftName = name;
        _draftBadgeText = badgeText;
        _isSelected = isSelected;
        _canMoveUp = canMoveUp;
        _canMoveDown = canMoveDown;
        _canDelete = canDelete;
        _select = select ?? throw new ArgumentNullException(nameof(select));
        _saveChanges = saveChanges ?? throw new ArgumentNullException(nameof(saveChanges));
        _moveUp = moveUp ?? throw new ArgumentNullException(nameof(moveUp));
        _moveDown = moveDown ?? throw new ArgumentNullException(nameof(moveDown));
        _delete = delete ?? throw new ArgumentNullException(nameof(delete));

        SelectCommand = new RelayCommand(() => _select(this));
        SaveChangesCommand = new RelayCommand(SaveChanges, () => CanSaveChanges);
        ResetDraftCommand = new RelayCommand(ResetDraft, () => IsDirty);
        MoveUpCommand = new RelayCommand(() => _moveUp(this), () => CanMoveUp);
        MoveDownCommand = new RelayCommand(() => _moveDown(this), () => CanMoveDown);
        DeleteCommand = new RelayCommand(() => _delete(this), () => CanDelete);
    }

    public string Id { get; }

    public string Name => _name;

    public string BadgeText => _badgeText;

    public string DraftName
    {
        get => _draftName;
        set
        {
            if (SetProperty(ref _draftName, value))
            {
                RaiseDraftStateChanged();
            }
        }
    }

    public string DraftBadgeText
    {
        get => _draftBadgeText;
        set
        {
            if (SetProperty(ref _draftBadgeText, value))
            {
                RaiseDraftStateChanged();
                OnPropertyChanged(nameof(BadgePreviewText));
            }
        }
    }

    public string BadgePreviewText => string.IsNullOrWhiteSpace(DraftBadgeText) ? "?" : DraftBadgeText.Trim();

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool CanMoveUp
    {
        get => _canMoveUp;
        set
        {
            if (SetProperty(ref _canMoveUp, value))
            {
                MoveUpCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool CanMoveDown
    {
        get => _canMoveDown;
        set
        {
            if (SetProperty(ref _canMoveDown, value))
            {
                MoveDownCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool CanDelete
    {
        get => _canDelete;
        set
        {
            if (SetProperty(ref _canDelete, value))
            {
                DeleteCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool IsDirty =>
        !string.Equals(DraftName.Trim(), Name, StringComparison.Ordinal)
        || !string.Equals(DraftBadgeText.Trim(), BadgeText, StringComparison.Ordinal);

    public bool CanSaveChanges =>
        !string.IsNullOrWhiteSpace(DraftName)
        && !string.IsNullOrWhiteSpace(DraftBadgeText)
        && IsDirty;

    public RelayCommand SelectCommand { get; }

    public RelayCommand SaveChangesCommand { get; }

    public RelayCommand ResetDraftCommand { get; }

    public RelayCommand MoveUpCommand { get; }

    public RelayCommand MoveDownCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public void UpdateSavedValues(string name, string badgeText)
    {
        _name = name;
        _badgeText = badgeText;
        _draftName = name;
        _draftBadgeText = badgeText;
        OnPropertyChanged(nameof(Name), nameof(BadgeText), nameof(DraftName), nameof(DraftBadgeText), nameof(BadgePreviewText), nameof(IsDirty), nameof(CanSaveChanges));
        SaveChangesCommand.NotifyCanExecuteChanged();
        ResetDraftCommand.NotifyCanExecuteChanged();
    }

    private void SaveChanges()
    {
        _saveChanges(this, DraftName.Trim(), DraftBadgeText.Trim());
    }

    private void ResetDraft()
    {
        DraftName = Name;
        DraftBadgeText = BadgeText;
    }

    private void RaiseDraftStateChanged()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(CanSaveChanges));
        SaveChangesCommand.NotifyCanExecuteChanged();
        ResetDraftCommand.NotifyCanExecuteChanged();
    }
}
