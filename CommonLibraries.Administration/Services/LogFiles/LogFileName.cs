using System.Text.RegularExpressions;
using CommonLibraries.Accounts.Services.Sessions;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// The names of the log files: <c>Shop-web-1-20260501.log</c>, and <c>Shop-web-1-20260501_001.log</c> when a day has more
/// than one. An application takes only files with its own name for log files.
/// </summary>
internal sealed partial class LogFileName(ApplicationName application)
{
    // The server name follows the first dash. Applications in one folder could otherwise take the files of another for theirs.
    private readonly string _application = application.Value.Replace('-', '_').Cut(64);

    /// <summary>The name that Serilog puts the day into, before the ending.</summary>
    public string PatternOf(string server) => $"{_application}-{Clean(server)}-.log";

    /// <summary>The server in the name of a file, or null when it is not a log file of this application.</summary>
    public string? ServerOf(string fileName)
    {
        var match = form().Match(fileName);
        return match.Success && match.Groups["application"].Value == _application ? match.Groups["server"].Value : null;
    }

    /// <summary>The name of a server as it is in the name of a file, where not every character may be.</summary>
    public static string Clean(string server) =>
        string.Concat(server.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));

    [GeneratedRegex(@"\A(?<application>[A-Za-z0-9_.]+)-(?<server>[A-Za-z0-9_.-]+)-[0-9]{8}(_[0-9]{3,})?\.log\z", RegexOptions.CultureInvariant)]
    private static partial Regex form();
}
