using CommonLibraries.AspNetCore.HostedJobs;
using CommonLibraries.Core.Settings;

namespace CommonLibraries;

/// <summary>Finds mistakes in the settings of scheduled jobs.</summary>
public static class JobSettingsExtensions
{
    private static readonly TimeSpan day = TimeSpan.FromDays(1);

    /// <summary>
    /// Reads the settings of a job that <c>IJobRunService</c> gives to one server. An interval that does not divide a day evenly becomes a
    /// problem when <c>FirstRunAt</c> is set: the schedule begins again each day, and its first run would be refused as too early.
    /// </summary>
    /// <typeparam name="T">The settings of the job.</typeparam>
    /// <param name="settings">Gets the problems.</param>
    /// <param name="section">The section of the job.</param>
    public static T ReadJob<T>(this SettingsReader settings, string section) where T : HostedJobSettings, new()
    {
        var job = settings.ReadSection<T>(section);
        var schedule = job.IntervalSettings;
        if (schedule?.FirstRunAt == null || schedule.Interval == null)
            return job;

        // With 7 hours, the last run of a day is 3 hours before the first of the next one.
        var interval = schedule.Interval.Value;
        var isPartOfDay = interval > TimeSpan.Zero && interval < day;
        if (isPartOfDay && day.Ticks % interval.Ticks != 0)
            settings.AddProblem($"{section}:IntervalSettings:Interval has to divide a day evenly, such as 06:00:00, because FirstRunAt is set.");
        return job;
    }
}
