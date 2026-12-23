using CommonLibraries.AspNetCore.Cache;

namespace CommonLibraries.AspNetCore.LongPollingJobs;

/// <summary>Settings of the long-running jobs.</summary>
public class LongPollingJobsSettings
{
    /// <summary>Names this server, for installations with several.</summary>
    public Func<IServiceProvider, string>? InstanceId { get; set; }

    /// <summary>How long a job may take when its start gives no other time; 10 minutes.</summary>
    public TimeSpan DefaultJobTimeout { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a status request waits for a running job to end before it answers; 2 seconds. Short jobs then need one request,
    /// and long ones fewer.
    /// </summary>
    public TimeSpan JobStatusResponseHoldback { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How often the status is read during that wait; half a second.</summary>
    public TimeSpan DelayDuration { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How long the state of a job stays in the <see cref="ICache"/>, which spares the database most status requests. Null uses
    /// no cache. With several servers, the cache has to be a shared one.
    /// </summary>
    public CacheOptions? CacheOptions { get; set; }

    /// <summary>
    /// How often a running job checks whether another server asked for its cancellation, at least a second. Null turns that off,
    /// and a job can then be cancelled only on the server that runs it.
    /// </summary>
    public TimeSpan? CancelWatchInterval { get; set; }
}
