using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace CommonLibraries.Administration.Services.AppConfig.LogLevels;

internal sealed class AppLogLevelService(IServiceProvider services, ILogger<AppLogLevelService> log) : IAppLogLevelService
{
    // Missing when the application does not log with ConfigureStandardLogging.
    private readonly ILogHelperService? _levels = services.GetService<ILogHelperService>();

    public bool CanChange => _levels != null;

    public string Text => string.Join(", ", current().Select(c => $"{c.Key} {c.Value}"));

    public void Apply()
    {
        if (_levels == null)
            return;
        var before = current();
        _levels.RevertToInitialConfig();
        // As a warning, so that it is in the log also when the old or the new level hides information.
        foreach (var (channel, level) in current().Where(c => before[c.Key] != c.Value))
            log.LogWarning("The log level {Channel} changed from {Old} to {New}", channel, before[channel], level);
    }

    private Dictionary<LogChannel, LogEventLevel> current() => Enum.GetValues<LogChannel>().ToDictionary(c => c, _levels!.GetCurrentMinLevel);
}
