using CommonLibraries.AspNetCore.Cli;

namespace CommonLibraries.AspNetCore.Services.LogHelperService;

/// <summary>
/// The name of this server for the names of its log files. A path in the section <c>Serilog</c> has it as <c>%SERVER_NAME%</c>, because
/// Serilog replaces environment variables in its settings.
/// </summary>
internal sealed class LogServer(string name)
{
    /// <summary>The environment variable. It is set in this process only.</summary>
    public const string Variable = "SERVER_NAME";

    private const string CommandEnding = "-command";

    /// <summary>The name as it is in the name of a file.</summary>
    public string Name { get; } = Clean(name);

    /// <summary>
    /// The name of this process. A command that runs beside the application, on the same server, gets another one: two processes that
    /// write one log file write over each other.
    /// </summary>
    /// <param name="server">The name of the server.</param>
    /// <param name="longest">The most characters of the result.</param>
    public static string OfProcess(string server, int longest = int.MaxValue)
    {
        if (!CliHelper.IsCommand)
            return server;
        var length = Math.Min(server.Length, longest - CommandEnding.Length);
        return $"{server[..length]}{CommandEnding}";
    }

    /// <summary>Replaces what cannot be in the name of a file, or would lead into another folder.</summary>
    public static string Clean(string server) =>
        string.Concat(server.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));
}
