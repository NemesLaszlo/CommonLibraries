using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Administration.Settings;

/// <summary>The section <c>Administration:ApiErrors</c>. Administrators change <see cref="KeepFor"/> on the app configuration page.</summary>
internal class ApiErrorSettings
{
    public const string Section = ServerSettings.Section + ":ApiErrors";

    /// <summary>How long an error is kept: a day to a year, 90 days by default.</summary>
    [Range(typeof(TimeSpan), "1.00:00:00", "365.00:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan KeepFor { get; set; } = TimeSpan.FromDays(90);

    /// <summary>
    /// The most errors that this server stores in a minute, 60 by default. A broken page that calls the API again and again cannot
    /// fill the database so.
    /// </summary>
    [Range(1, 10_000)]
    public int MaxPerMinute { get; set; } = 60;
}
