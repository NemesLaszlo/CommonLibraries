using CommonLibraries.AspNetCore.HostedJobs;

namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// The section <c>LoginSettings:CleanUp</c>: when ended sessions, used links and old attempts are deleted. On by default, at the
/// start and then every hour. Changes take effect while the application runs.
/// </summary>
public class CleanUpSettings : HostedJobSettings
{
    internal const string Section = LoginSettings.Section + ":CleanUp";

    /// <summary>The defaults.</summary>
    public CleanUpSettings()
    {
        Enabled = true;
        IntervalSettings.Interval = TimeSpan.FromHours(1);
    }
}
