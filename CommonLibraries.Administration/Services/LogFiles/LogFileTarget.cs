using System.Globalization;
using System.Text.RegularExpressions;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// Where Serilog writes the log files of this server, and how it names them. All of it is in the first entry <c>File</c> of
/// <c>Serilog:WriteTo</c>, so there is one place where the log is set up.
/// </summary>
internal sealed class LogFileTarget
{
    private const string ServerPlace = $"%{LogServer.Variable}%";

    private readonly string _timeFormat = "";
    private readonly Regex? _name;
    private readonly Regex? _lockName;

    public LogFileTarget(IConfiguration configuration, ServerName server)
    {
        Server = LogServer.Clean(server.Value);
        var args = configuration.GetSection("Serilog:WriteTo").GetChildren().FirstOrDefault(t => t["Name"] == "File")?.GetSection("Args");
        var path = args?["path"];
        if (args == null || string.IsNullOrWhiteSpace(path))
            return;

        var fileName = Path.GetFileName(path);
        // As Serilog does it: a relative folder is below the working directory.
        Folder = Path.GetFullPath(Path.Combine(".", expand(Path.GetDirectoryName(path) ?? "")));
        NameFile = Path.Combine(Folder, $"{lockNameOf(expand(fileName))}.lock");
        // With both, Serilog takes the template.
        HasLineFormat = args["outputTemplate"] == null && args["formatter"]?.Contains(typeof(LogLineFormat).FullName!, StringComparison.Ordinal) == true;
        KeepFor = TimeSpan.TryParse(args["retainedFileTimeLimit"], CultureInfo.InvariantCulture, out var limit) ? limit : null;
        _timeFormat = timeFormatOf(args["rollingInterval"]);
        _name = formOf(fileName);
        _lockName = lockFormOf(fileName);
    }

    /// <summary>This server, as it is in the names of its files.</summary>
    public string Server { get; }

    /// <summary>The folder of the files, or null when the log does not go into files.</summary>
    public string? Folder { get; }

    /// <summary>A file that only one process with the name of this server can have open.</summary>
    public string? NameFile { get; }

    /// <summary>True when the files have the form of <see cref="LogLineFormat"/>. Without it, a search finds nothing.</summary>
    public bool HasLineFormat { get; }

    /// <summary>How long a file is kept, or null when the entry has no limit for the time.</summary>
    public TimeSpan? KeepFor { get; }

    /// <summary>
    /// The server in the name of a file, or null when it is not a log file of this application. When the names have no server, all files
    /// are those of this one.
    /// </summary>
    public string? ServerOf(string fileName) => serverIn(_name, fileName);

    /// <summary>The server whose name this file keeps, or null when it is another file.</summary>
    public string? ServerOfLock(string fileName) => serverIn(_lockName, fileName);

    /// <summary>True when a server that runs can still write into this file: no new one has begun since.</summary>
    /// <param name="fileName">The name of a log file.</param>
    /// <param name="now">The time of this server.</param>
    public bool IsCurrent(string fileName, DateTime now)
    {
        // A format may not be empty. Without a time in the names, there is only the one file.
        var time = _timeFormat.Length == 0 ? "" : now.ToString(_timeFormat, CultureInfo.InvariantCulture);
        return _name?.Match(fileName).Groups["time"].Value == time;
    }

    private string? serverIn(Regex? form, string fileName)
    {
        var match = form?.Match(fileName);
        if (match?.Success != true)
            return null;
        return match.Groups["server"] is { Success: true } server ? server.Value : Server;
    }

    // Serilog puts the time and, for a file that got too large, a number between the name and the ending.
    private Regex formOf(string fileName) => new($@"\A{formOfServer(Path.GetFileNameWithoutExtension(fileName))}(?<time>[0-9]{{{_timeFormat.Length}}})" +
        $@"(_[0-9]{{3,}})?{escape(Path.GetExtension(fileName))}\z", RegexOptions.CultureInvariant);

    private Regex lockFormOf(string fileName) => new($@"\A{formOfServer(lockNameOf(fileName))}\.lock\z", RegexOptions.CultureInvariant);

    private string formOfServer(string name)
    {
        var parts = name.Split(ServerPlace, 2);
        return parts.Length == 1 ? escape(parts[0]) : $"{escape(parts[0])}(?<server>[A-Za-z0-9_.-]+){escape(parts[1])}";
    }

    private static string lockNameOf(string fileName) => Path.GetFileNameWithoutExtension(fileName).TrimEnd('-', '_', '.');

    private string escape(string part) => Regex.Escape(expand(part));

    private string expand(string part) => Environment.ExpandEnvironmentVariables(part.Replace(ServerPlace, Server, StringComparison.Ordinal));

    private static string timeFormatOf(string? rollingInterval)
    {
        _ = Enum.TryParse<RollingInterval>(rollingInterval, ignoreCase: true, out var interval);
        return interval switch
        {
            RollingInterval.Year => "yyyy",
            RollingInterval.Month => "yyyyMM",
            RollingInterval.Day => "yyyyMMdd",
            RollingInterval.Hour => "yyyyMMddHH",
            RollingInterval.Minute => "yyyyMMddHHmm",
            _ => ""
        };
    }
}
