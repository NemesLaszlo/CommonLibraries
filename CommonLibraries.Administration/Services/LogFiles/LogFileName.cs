using System.Globalization;
using System.Text.RegularExpressions;
using CommonLibraries.Accounts.Services.Sessions;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// The names of the log files: <c>Shop-web-1-20260501.log</c>, and <c>Shop-web-1-20260501_001.log</c> when a day has more
/// than one. An application takes only files with its own name for log files.
/// </summary>
internal sealed partial class LogFileName(ApplicationName application)
{
    private const string DayFormat = "yyyyMMdd";

    // The server name follows the first dash. Applications in one folder could otherwise take the files of another for theirs.
    private readonly string _application = application.Value.Replace('-', '_').Cut(64);

    /// <summary>The name of a file. The first one of a day has the number 0.</summary>
    public string NameOf(string server, DateOnly day, int number) => string.Create(CultureInfo.InvariantCulture,
        $"{_application}-{Clean(server)}-{day.ToString(DayFormat, CultureInfo.InvariantCulture)}{(number == 0 ? "" : $"_{number:000}")}.log");

    /// <summary>The name of the file with which the processes of a server take turns.</summary>
    public string LockOf(string server) => $"{_application}-{Clean(server)}.lock";

    /// <summary>The server in the name of a file, or null when it is not a log file of this application.</summary>
    public string? ServerOf(string fileName)
    {
        var match = form().Match(fileName);
        return match.Success && match.Groups["application"].Value == _application ? match.Groups["server"].Value : null;
    }

    /// <summary>The day and the number in the name of a file, or null when it is not a log file of this server.</summary>
    public (DateOnly Day, int Number)? PlaceOf(string fileName, string server)
    {
        if (ServerOf(fileName) != Clean(server))
            return null;
        var match = form().Match(fileName);
        var number = 0;
        return DateOnly.TryParseExact(match.Groups["day"].Value, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) &&
            (!match.Groups["number"].Success || int.TryParse(match.Groups["number"].Value, CultureInfo.InvariantCulture, out number))
            ? (day, number)
            : null;
    }

    /// <summary>The name of a server as it is in the name of a file, where not every character may be.</summary>
    public static string Clean(string server) =>
        string.Concat(server.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));

    [GeneratedRegex(@"\A(?<application>[A-Za-z0-9_.]+)-(?<server>[A-Za-z0-9_.-]+)-(?<day>[0-9]{8})(_(?<number>[0-9]{3,}))?\.log\z", RegexOptions.CultureInvariant)]
    private static partial Regex form();
}
