using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Verus.Companies.Infrastructure.Persistence;

/// <summary>
/// Stores every <see cref="DateTimeOffset"/> as a UTC instant. SQLite in particular
/// cannot order <see cref="DateTimeOffset"/> columns natively, so normalising on
/// write keeps "sort by created date" correct on every supported provider.
/// </summary>
public sealed class DateTimeOffsetConverter : ValueConverter<DateTimeOffset, DateTime>
{
    public DateTimeOffsetConverter()
        : base(
            static value => value.UtcDateTime,
            static value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)))
    {
    }
}
