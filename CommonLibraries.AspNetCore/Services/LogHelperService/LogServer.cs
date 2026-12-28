namespace CommonLibraries.AspNetCore.Services.LogHelperService;

/// <summary>
/// The name of this server for the names of its log files. A path in the section <c>Serilog</c> has it as <c>%SERVER_NAME%</c>, because
/// Serilog replaces environment variables in its settings.
/// </summary>
internal sealed class LogServer(string name)
{
    /// <summary>The environment variable. It is set in this process only.</summary>
    public const string Variable = "SERVER_NAME";

    /// <summary>The name as it is in the name of a file.</summary>
    public string Name { get; } = Clean(name);

    /// <summary>Replaces what cannot be in the name of a file, or would lead into another folder.</summary>
    public static string Clean(string server) =>
        string.Concat(server.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));
}
