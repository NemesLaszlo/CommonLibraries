using Serilog.Events;

namespace CommonLibraries.AspNetCore.Services.LogHelperService;

/// <summary>Changes how much is logged while the application runs, for example from an admin page.</summary>
public interface ILogHelperService
{
    /// <summary>The lowest level that is logged now.</summary>
    LogEventLevel GetCurrentMinLevel(LogChannel channel);

    /// <summary>Changes the lowest level that is logged, until the next start.</summary>
    LogEventLevel SetCurrentMinLevel(LogChannel channel, LogEventLevel level);

    /// <summary>Goes back to the levels of the configuration.</summary>
    void RevertToInitialConfig();
}

/// <summary>The sources of log lines whose level can be set.</summary>
public enum LogChannel
{
    /// <summary>The application, and everything not covered by the others.</summary>
    Default,

    /// <summary>ASP.NET Core, EF Core and other Microsoft libraries.</summary>
    Microsoft,

    /// <summary>The .NET runtime libraries.</summary>
    System
}
