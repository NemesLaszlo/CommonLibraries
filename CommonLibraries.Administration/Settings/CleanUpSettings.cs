using CommonLibraries.AspNetCore.HostedJobs;

namespace CommonLibraries.Administration.Settings;

/// <summary>
/// The section <c>Administration:CleanUp</c>: when old audit entries, old API errors and old log files of servers that are gone are
/// deleted. On by default, at the start and then every day. Changes take effect while the application runs.
/// </summary>
internal class CleanUpSettings : HostedJobSettings
{
    public const string Section = ServerSettings.Section + ":CleanUp";

    /// <summary>The defaults.</summary>
    public CleanUpSettings()
    {
        Enabled = true;
        IntervalSettings.Interval = TimeSpan.FromDays(1);
    }
}
