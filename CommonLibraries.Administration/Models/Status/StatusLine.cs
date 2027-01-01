using System.Globalization;

namespace CommonLibraries.Administration.Models.Status;

/// <summary>
/// One line of the status page. Never put a password, a key, a connection string or a path into one: everybody who may open the page sees
/// it.
/// </summary>
public sealed record StatusLine
{
    private StatusLine(string section, string name, string value, StatusValueType type, StatusState state) =>
        (Section, Name, Value, Type, State) = (section, name, value, type, state);

    /// <summary>The group of lines it belongs to.</summary>
    public string Section { get; }

    /// <summary>What the line is about. The page has the words for it.</summary>
    public string Name { get; }

    /// <summary>
    /// The one of several that the line is about, such as a job. It is a name that the page shows as it is. Null when there is only one.
    /// </summary>
    public string? Subject { get; init; }

    /// <summary>The value, in the form that <see cref="Type"/> says.</summary>
    public string Value { get; }

    /// <summary>How to read <see cref="Value"/>.</summary>
    public StatusValueType Type { get; }

    /// <summary>Whether the value is good.</summary>
    public StatusState State { get; }

    /// <summary>A line with a text.</summary>
    public static StatusLine Text(string section, string name, string value, StatusState state = StatusState.None) =>
        new(section, name, value, StatusValueType.Text, state);

    /// <summary>A line with a number.</summary>
    public static StatusLine Number(string section, string name, long value, StatusState state = StatusState.None) =>
        new(section, name, value.ToString(CultureInfo.InvariantCulture), StatusValueType.Number, state);

    /// <summary>A line with a time. A local one is converted.</summary>
    /// <param name="section">The group.</param>
    /// <param name="name">What the line is about.</param>
    /// <param name="value">The time in UTC, or null for never.</param>
    /// <param name="state">Whether the value is good.</param>
    public static StatusLine Time(string section, string name, DateTime? value, StatusState state = StatusState.None) =>
        new(section, name, value is { } time ? utcOf(time).ToString("O", CultureInfo.InvariantCulture) : "", StatusValueType.Time, state);

    /// <summary>A line with a length of time.</summary>
    public static StatusLine Duration(string section, string name, TimeSpan value, StatusState state = StatusState.None) =>
        new(section, name, ((long)value.TotalSeconds).ToString(CultureInfo.InvariantCulture), StatusValueType.Duration, state);

    /// <summary>A line that says yes or no.</summary>
    public static StatusLine YesNo(string section, string name, bool value, StatusState state = StatusState.None) =>
        new(section, name, value ? "true" : "false", StatusValueType.YesNo, state);

    // An unspecified kind is UTC: that is how times come out of most databases.
    private static DateTime utcOf(DateTime time) =>
        time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);
}
