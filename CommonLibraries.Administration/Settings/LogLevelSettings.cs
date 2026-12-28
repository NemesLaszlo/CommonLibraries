using Microsoft.Extensions.Configuration;
using Serilog.Events;

namespace CommonLibraries.Administration.Settings;

/// <summary>
/// The part of the section <c>Serilog</c> that administrators change: from which level on the log has an entry. Only for the page. The
/// logger gets the levels from <c>ILogHelperService</c>.
/// </summary>
internal class LogLevelSettings
{
    public const string Section = "Serilog:MinimumLevel";

    /// <summary>The application, and everything that has no level of its own.</summary>
    public LogEventLevel Default { get; set; }

    /// <summary>ASP.NET Core, EF Core and other libraries of Microsoft.</summary>
    [ConfigurationKeyName("Override:Microsoft")]
    public LogEventLevel Microsoft { get; set; }

    /// <summary>The libraries of .NET.</summary>
    [ConfigurationKeyName("Override:System")]
    public LogEventLevel System { get; set; }
}
