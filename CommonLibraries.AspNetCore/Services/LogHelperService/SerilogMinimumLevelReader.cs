using Microsoft.Extensions.Configuration;
using Serilog.Events;

namespace CommonLibraries.AspNetCore.Services.LogHelperService;

/// <summary>
/// Reads the configured (appsettings / environment) minimum level of a log channel. This is the level the
/// <see cref="ILogHelperService"/> switches start with and return to on <see cref="ILogHelperService.RevertToInitialConfig"/>.
/// </summary>
internal static class SerilogMinimumLevelReader
{
    public const LogEventLevel FallbackLevel = LogEventLevel.Information;

    private const string ScalarMinimumLevelKey = "Serilog:MinimumLevel";

    /// <summary>
    /// Resolution order: the channel key (<c>Serilog:MinimumLevel:Default</c>, <c>:Override:Microsoft</c>,
    /// <c>:Override:System</c>), then that of the default channel, then the scalar form <c>"Serilog": { "MinimumLevel": "Warning" }</c>, then Information.
    /// Level names are case-insensitive (environment variables are often written in lower case).
    /// </summary>
    public static LogEventLevel Read(IConfiguration configuration, LogChannel channel) =>
        TryParse(configuration[ChannelKey(channel)])
        ?? TryParse(configuration[ChannelKey(LogChannel.Default)])
        ?? TryParse(configuration[ScalarMinimumLevelKey])
        ?? FallbackLevel;

    public static string ChannelKey(LogChannel channel) => channel switch
    {
        LogChannel.Default => "Serilog:MinimumLevel:Default",
        LogChannel.Microsoft => "Serilog:MinimumLevel:Override:Microsoft",
        LogChannel.System => "Serilog:MinimumLevel:Override:System",
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null)
    };

    private static LogEventLevel? TryParse(string? value) =>
        Enum.TryParse<LogEventLevel>(value?.Trim(), ignoreCase: true, out var level) && Enum.IsDefined(level)
            ? level
            : null;
}
