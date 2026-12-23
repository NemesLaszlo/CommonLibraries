using Microsoft.Extensions.Configuration;
using Serilog.Core;
using Serilog.Events;

namespace CommonLibraries.AspNetCore.Services.LogHelperService;

internal sealed class LogHelperService(IConfiguration configuration) : ILogHelperService
{
    private readonly Dictionary<LogChannel, LoggingLevelSwitch> _switches = Enum.GetValues<LogChannel>()
        .ToDictionary(channel => channel, channel => new LoggingLevelSwitch(SerilogMinimumLevelReader.Read(configuration, channel)));

    public LoggingLevelSwitch SwitchOf(LogChannel channel) => _switches[channel];

    public LogEventLevel GetCurrentMinLevel(LogChannel channel) => _switches[channel].MinimumLevel;

    public LogEventLevel SetCurrentMinLevel(LogChannel channel, LogEventLevel level) => _switches[channel].MinimumLevel = level;

    public void RevertToInitialConfig()
    {
        foreach (var (channel, level) in _switches)
            level.MinimumLevel = SerilogMinimumLevelReader.Read(configuration, channel);
    }
}
