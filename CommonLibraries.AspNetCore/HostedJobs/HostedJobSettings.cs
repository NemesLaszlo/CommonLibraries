namespace CommonLibraries.AspNetCore.HostedJobs;

/// <summary>Base class of a job's settings. Changes in the configuration take effect while the application runs.</summary>
public abstract class HostedJobSettings
{
    /// <summary>True to run the job.</summary>
    public bool Enabled { get; set; }

    /// <summary>When the job runs.</summary>
    public IntervalSettings IntervalSettings { get; set; } = new();
}

/// <summary>When a job runs.</summary>
public class IntervalSettings
{
    /// <summary>The time of day of the first run, in the time zone of the server. Null runs the job at the start of the application.</summary>
    public TimeSpan? FirstRunAt { get; set; }

    /// <summary>The time from one run to the next; a day by default, and at least a second.</summary>
    public TimeSpan? Interval { get; set; }

    /// <summary>Runs only on these days of the week. Null or empty means every day.</summary>
    public DayOfWeek[]? DayFilter { get; set; }

    /// <summary>Runs only on these days of the month (1-31). Null or empty means every day.</summary>
    public int[]? DateFilter { get; set; }

    /// <summary>Runs only in these months (1-12). Null or empty means every month.</summary>
    public int[]? MonthFilter { get; set; }
}
