namespace EndOfDayCheck.App.Infrastructure;

public interface IClock
{
    DateTimeOffset Now { get; }
}
