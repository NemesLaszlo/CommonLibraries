using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CommonLibraries.Administration.Services.Export;

/// <summary>
/// Writes a CSV file for a spreadsheet, line by line, straight into a response. The values come from everybody who uses the application, so
/// none of them may become a formula.
/// </summary>
internal sealed partial class CsvWriter(Stream stream, CsvSeparator separator) : IAsyncDisposable
{
    // Without the mark at the beginning, spreadsheets read letters such as é wrongly.
    private readonly StreamWriter _writer = new(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);

    private readonly char _separator = separator switch { CsvSeparator.Semicolon => ';', CsvSeparator.Tab => '\t', _ => ',' };

    /// <summary>Writes a line. Times are written in UTC.</summary>
    public Task WriteLineAsync(IEnumerable<object?> values, CancellationToken cancelToken) =>
        _writer.WriteAsync($"{string.Join(_separator, values.Select(cell))}\r\n".AsMemory(), cancelToken);

    public ValueTask DisposeAsync() => _writer.DisposeAsync();

    private static string cell(object? value)
    {
        var text = value switch
        {
            null => "",
            DateTime time => (time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : time).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
        };
        // A spreadsheet shows a value after an apostrophe as it is, and does not calculate it.
        var guard = formula().IsMatch(text) ? "'" : "";
        return $"\"{guard}{lineBreak().Replace(text, " ").Replace("\"", "\"\"")}\"";
    }

    // The wide forms are on Japanese and Chinese keyboards, and count as well.
    [GeneratedRegex(@"^ *[\t\r]|^\s*[=+\-@\uFF1D\uFF0B\uFF0D\uFF20]")]
    private static partial Regex formula();

    [GeneratedRegex(@"\r\n|[\r\n\v\f\u0085\u2028\u2029]")]
    private static partial Regex lineBreak();
}
