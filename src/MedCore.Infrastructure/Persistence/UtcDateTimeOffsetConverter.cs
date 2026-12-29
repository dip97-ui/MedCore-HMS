using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MedCore.Infrastructure.Persistence;

/// <summary>
/// Timestamps are stored as UTC and read back as DateTimeOffset. Keeping the
/// column a plain UTC datetime means range filters translate on every provider
/// (SQL Server datetime2 and SQLite text both order correctly), instead of
/// depending on provider support for offset comparisons.
/// </summary>
public class UtcDateTimeOffsetConverter : ValueConverter<DateTimeOffset, DateTime>
{
    public UtcDateTimeOffsetConverter()
        : base(
            value => value.UtcDateTime,
            value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)))
    {
    }
}
