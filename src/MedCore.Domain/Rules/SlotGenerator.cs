using MedCore.Domain.Entities;

namespace MedCore.Domain.Rules;

/// <summary>
/// Expands a doctor's repeating weekly availability into concrete bookable slots
/// for one day. Pure function: no database, no clock, so it is cheap to test.
/// </summary>
public static class SlotGenerator
{
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> ForDay(
        IEnumerable<DoctorAvailability> availability,
        DateOnly day,
        TimeSpan hospitalUtcOffset)
    {
        var results = new List<(DateTimeOffset, DateTimeOffset)>();
        var dayStartUtc = new DateTimeOffset(
            day.ToDateTime(TimeOnly.MinValue),
            hospitalUtcOffset);

        foreach (var window in availability.Where(a => a.IsActive && a.DayOfWeek == (int)day.DayOfWeek))
        {
            if (window.SlotMinutes <= 0) continue;
            if (window.EndMinute <= window.StartMinute) continue;

            var cursor = window.StartMinute;
            while (cursor + window.SlotMinutes <= window.EndMinute)
            {
                var start = dayStartUtc.AddMinutes(cursor);
                var end = start.AddMinutes(window.SlotMinutes);
                results.Add((start, end));
                cursor += window.SlotMinutes;
            }
        }

        return results.OrderBy(r => r.Item1).ToList();
    }
}
