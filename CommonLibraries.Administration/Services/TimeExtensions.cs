namespace CommonLibraries.Administration.Services;

internal static class TimeExtensions
{
    /// <summary>A time of a query string. ASP.NET Core has turned one with an offset into UTC already.</summary>
    public static DateTime? AsUtc(this DateTime? time) => time == null ? null : DateTime.SpecifyKind(time.Value, DateTimeKind.Utc);

    /// <summary>A time for an exported file: in UTC, without the part of a second.</summary>
    public static DateTime ToUtcSeconds(this DateTime time)
    {
        var utc = time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : time;
        return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerSecond));
    }
}
