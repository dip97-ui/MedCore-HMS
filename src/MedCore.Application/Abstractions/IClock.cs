namespace MedCore.Application.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }

    /// <summary>Today's date in the hospital's own timezone.</summary>
    DateOnly TodayFor(string timeZoneId);
}
