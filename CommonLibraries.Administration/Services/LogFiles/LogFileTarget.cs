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

    private readonly string _server;
    private readonly Regex? _name;

    public LogFileTarget(IConfiguration configuration, ServerName server)
    {
        _server = LogServer.Clean(server.Value);
        var args = configuration.GetSection("Serilog:WriteTo").GetChildren().FirstOrDefault(t => t["Name"] == "File")?.GetSection("Args");
        var path = args?["path"];
        if (args == null || string.IsNullOrWhiteSpace(path))
            return;

        var fileName = Path.GetFileName(path);
        // As Serilog does it: a relative folder is below the working directory.
        Folder = Path.GetFullPath(Path.Combine(".", expand(Path.GetDirectoryName(path) ?? "")));
        NameFile = Path.Combine(Folder, $"{Path.GetFileNameWithoutExtension(expand(fileName)).TrimEnd('-', '_', '.')}.lock");
        // With both, Serilog takes the template.
        HasLineFormat = args["outputTemplate"] == null && args["formatter"]?.Contains(typeof(LogLineFormat).FullName!, StringComparison.Ordinal) == true;
        _name = formOf(fileName, args["rollingInterval"]);
    }

    /// <summary>The folder of the files, or null when the log does not go into files.</summary>
    public string? Folder { get; }

    /// <summary>A file that only one process with the name of this server can have open.</summary>
    public string? NameFile { get; }

    /// <summary>True when the files have the form of <see cref="LogLineFormat"/>. Without it, a search finds nothing.</summary>
    public bool HasLineFormat { get; }

    /// <summary>
    /// The server in the name of a file, or null when it is not a log file of this application. When the names have no server, all files
    /// are those of this one.
    /// </summary>
    public string? ServerOf(string fileName)
    {
        var match = _name?.Match(fileName);
        if (match?.Success != true)
            return null;
        return match.Groups["server"] is { Success: true } server ? server.Value : _server;
    }

    // Serilog puts the time and, for a file that got too large, a number between the name and the ending.
    private Regex formOf(string fileName, string? rollingInterval)
    {
        var parts = Path.GetFileNameWithoutExtension(fileName).Split(ServerPlace, 2);
        var server = parts.Length == 1 ? "" : $"(?<server>[A-Za-z0-9_.-]+){escape(parts[1])}";
        return new Regex($@"\A{escape(parts[0])}{server}[0-9]{{{digitsOf(rollingInterval)}}}(_[0-9]{{3,}})?{escape(Path.GetExtension(fileName))}\z",
            RegexOptions.CultureInvariant);
    }

    private string escape(string part) => Regex.Escape(expand(part));

    private string expand(string part) => Environment.ExpandEnvironmentVariables(part.Replace(ServerPlace, _server, StringComparison.Ordinal));

    private static int digitsOf(string? rollingInterval)
    {
        _ = Enum.TryParse<RollingInterval>(rollingInterval, ignoreCase: true, out var interval);
        return interval switch
        {
            RollingInterval.Year => 4,
            RollingInterval.Month => 6,
            RollingInterval.Day => 8,
            RollingInterval.Hour => 10,
            RollingInterval.Minute => 12,
            _ => 0
        };
    }
}
