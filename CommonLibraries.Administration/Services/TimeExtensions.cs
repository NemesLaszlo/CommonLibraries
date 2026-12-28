namespace CommonLibraries.Administration.Services;

internal static class TimeExtensions
{
    /// <summary>A time of a query string. ASP.NET Core has turned one with an offset into UTC already.</summary>
    public static DateTime? AsUtc(this DateTime? time) => time == null ? null : DateTime.SpecifyKind(time.Value, DateTimeKind.Utc);
}
