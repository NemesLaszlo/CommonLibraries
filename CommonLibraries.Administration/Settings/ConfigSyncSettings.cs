using CommonLibraries.AspNetCore.HostedJobs;

namespace CommonLibraries.Administration.Settings;

/// <summary>
/// The section <c>ConfigSync</c>: how often a node looks for settings that administrators saved on another node. It matters in multi-node
/// installations. Changes take effect while the application runs.
/// </summary>
internal class ConfigSyncSettings : HostedJobSettings
{
    public const string Section = "ConfigSync";

    /// <summary>The defaults. A look asks for one short row, so it costs the database next to nothing.</summary>
    public ConfigSyncSettings()
    {
        Enabled = true;
        IntervalSettings.Interval = TimeSpan.FromSeconds(10);
    }
}
