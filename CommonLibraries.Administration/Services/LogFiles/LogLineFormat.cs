using System.Globalization;
using CommonLibraries.AspNetCore.Filters;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Display;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// The form of an entry: <c>2026-05-01 12:00:00.123 INF [0HNB2V5QK3M7A:00000003] text</c>, in UTC. All further lines of an entry are
/// indented. So a line that starts with a time is always a new entry, and a logged value cannot pretend to be one. Settings files name
/// this class as the <c>formatter</c> of the log files, so it keeps its name and its namespace.
/// </summary>
internal sealed class LogLineFormat : ITextFormatter
{
    /// <summary>Every further line of an entry starts with it.</summary>
    public const string Indent = "  ";

    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss.fff";
    private const int IdLength = 64;

    // Before the id: the time, the level, and " " and "[" around it.
    private const int LevelStart = 24;
    private const int LevelLength = 3;
    private const int IdStart = LevelStart + LevelLength + 2;

    private static readonly string[] levels = ["VRB", "DBG", "INF", "WRN", "ERR", "FTL"];
    private static readonly MessageTemplateTextFormatter message = new("{Message:lj}", CultureInfo.InvariantCulture);

    public void Format(LogEvent logEvent, TextWriter output)
    {
        var id = logEvent.Properties.TryGetValue("RequestId", out var value) && value is ScalarValue { Value: string text } ? IdOf(text) : "";
        output.Write($"{logEvent.Timestamp.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)} {levels[(int)logEvent.Level]} [{id}] ");
        using var entry = new StringWriter(CultureInfo.InvariantCulture);
        message.Format(logEvent, entry);
        if (logEvent.Exception != null)
            entry.Write($"\n{logEvent.Exception}");
        // The values are redacted already. This finds an address in the text of an exception, or in a message put together by hand.
        var isFirst = true;
        foreach (var line in RequestUrlRedactor.RedactUrlsIn(entry.ToString()).AsSpan().EnumerateLines())
        {
            if (!isFirst)
                output.Write($"\n{Indent}");
            output.Write(RequestUrlRedactor.EncodeControlCharacters(line.ToString()));
            isFirst = false;
        }
        output.Write('\n');
    }

    /// <summary>The id as it is in a file.</summary>
    public static string IdOf(string requestId) => requestId.ToColumn(IdLength).Replace(']', ')');

    /// <summary>Reads the first line of an entry. False for a line that belongs to the entry before it.</summary>
    /// <param name="line">The line, or its beginning.</param>
    /// <param name="head">What is in front of the text.</param>
    public static bool TryRead(string line, out LogLineHead head)
    {
        head = default;
        if (!TryReadTime(line, out var at))
            return false;
        var end = line.IndexOf(']', IdStart);
        if (end < 0)
            return false;
        head = new LogLineHead(at, line.Substring(LevelStart, LevelLength), line[IdStart..end], line[Math.Min(end + 2, line.Length)..]);
        return true;
    }

    /// <summary>Reads the time that an entry starts with. False for a line in another format, whose time may be that of another zone.</summary>
    public static bool TryReadTime(string line, out DateTime at)
    {
        at = default;
        return line.Length >= IdStart && line[IdStart - 1] == '[' && DateTime.TryParseExact(line.AsSpan(0, TimeFormat.Length), TimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at);
    }
}
