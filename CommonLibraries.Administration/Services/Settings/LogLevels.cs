using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace CommonLibraries.Administration.Services.Settings;

/// <summary>Lets the logger follow the levels of the settings page while the application runs.</summary>
internal sealed class LogLevels(IServiceProvider services, ILogger<LogLevels> log)
{
    // Missing when the application does not log with ConfigureStandardLogging.
    private readonly ILogHelperService? _levels = services.GetService<ILogHelperService>();

    /// <summary>True when the library sets the levels of this application.</summary>
    public bool CanChange => _levels != null;

    /// <summary>The levels of this node, for people: <c>Default Information, Microsoft Warning, System Warning</c>.</summary>
    public string Text => string.Join(", ", current().Select(c => $"{c.Key} {c.Value}"));

    /// <summary>Takes the levels over that the settings have now.</summary>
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
