namespace EndOfDayCheck.App.ViewModels;

public sealed class NotificationRequestedEventArgs : EventArgs
{
    public required string Title { get; init; }

    public required string Message { get; init; }
}
