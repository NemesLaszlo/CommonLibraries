using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CommonLibraries.Core.Database;

/// <summary>
/// Stores times in UTC. PostgreSQL insists on it, the other engines forget it: a time would come back without its zone, and a browser would
/// read it as local time. All engines keep microseconds, so a time is cut to them before it is saved.
/// </summary>
/// <example><code>configurationBuilder.Properties&lt;DateTime&gt;().HaveConversion&lt;UtcConverter&gt;();</code></example>
public sealed class UtcConverter()
    : ValueConverter<DateTime, DateTime>(time => ToDatabase(time), time => DateTime.SpecifyKind(time, DateTimeKind.Utc))
{
    // A time without a zone counts as UTC, because that is what the database holds.
    private static DateTime ToDatabase(DateTime time)
    {
        var utc = time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : time;
        return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
    }
}
