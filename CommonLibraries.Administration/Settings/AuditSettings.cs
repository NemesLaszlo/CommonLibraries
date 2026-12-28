using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Administration.Settings;

/// <summary>The section <c>Administration:Audit</c>. Administrators change it on the app configuration page.</summary>
internal class AuditSettings
{
    public const string Section = ServerSettings.Section + ":Audit";

    /// <summary>How long an entry is kept: 30 days to 10 years, a year by default.</summary>
    [Range(typeof(TimeSpan), "30.00:00:00", "3650.00:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan KeepFor { get; set; } = TimeSpan.FromDays(365);
}
