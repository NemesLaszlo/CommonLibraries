using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.LongPollingJobs;

/// <summary>
/// Starts jobs that outlive their request, and tells how they are doing. The caller gets an id and polls with it, so no
/// connection has to stay open.
/// </summary>
/// <typeparam name="TError">The application's error codes.</typeparam>
public interface ILongPollingJobService<TError> where TError : struct, Enum
{
    /// <summary>Starts a job, and waits a moment in case it is a short one.</summary>
    /// <param name="context">The input. It is stored in the database as JSON.</param>
    /// <param name="customTimeout">Replaces <see cref="LongPollingJobsSettings.DefaultJobTimeout"/>.</param>
    /// <param name="extraInit">Sets properties of the job before it runs.</param>
    /// <param name="customJobHoldbackTime">Replaces <see cref="LongPollingJobsSettings.JobStatusResponseHoldback"/>.</param>
    /// <param name="cancelToken">Cancels the start and the wait, not the job.</param>
    Task<LongPollingJobInfoDTO<TError, TContext, TProgress, TResult>> StartJob<TJob, TContext, TProgress, TResult>(TContext context,
        TimeSpan? customTimeout = null, Action<TJob>? extraInit = null, TimeSpan? customJobHoldbackTime = null,
        CancellationToken cancelToken = default)
        where TJob : Job<TError, TContext, TProgress, TResult>;

    /// <summary>Starts a function as a job, and waits a moment in case it is a short one.</summary>
    /// <param name="jobName">The name of the job.</param>
    /// <param name="context">The input. It is stored in the database as JSON.</param>
    /// <param name="work">The function. Take services from its provider: those of the request may be gone while it runs.</param>
    /// <param name="customTimeout">Replaces <see cref="LongPollingJobsSettings.DefaultJobTimeout"/>.</param>
    /// <param name="customJobHoldbackTime">Replaces <see cref="LongPollingJobsSettings.JobStatusResponseHoldback"/>.</param>
    /// <param name="cancelToken">Cancels the start and the wait, not the job.</param>
    Task<LongPollingJobInfoDTO<TError, TContext, string, TResult>> StartLambdaJob<TContext, TResult>(string? jobName, TContext context,
        Func<TContext, IServiceProvider, CancellationToken, Func<string, Task>, ILogger, Task<TResult>> work,
        TimeSpan? customTimeout = null, TimeSpan? customJobHoldbackTime = null, CancellationToken cancelToken = default);

    /// <summary>
    /// The state of a job, or null when there is none with this id. While the job runs, the answer waits up to the holdback time.
    /// The service does not know who started a job: check that the caller may see it.
    /// </summary>
    /// <param name="jobId">The id from the start.</param>
    /// <param name="overrideHoldbackTime">Replaces <see cref="LongPollingJobsSettings.JobStatusResponseHoldback"/>.</param>
    /// <param name="cancelToken">Cancels the wait.</param>
    Task<LongPollingJobInfoDTO<TError, TContext, TProgress, TResult>?> GetJobInfo<TContext, TProgress, TResult>(Guid jobId,
        TimeSpan? overrideHoldbackTime = null, CancellationToken cancelToken = default);

    /// <summary>Asks a job to stop, wherever it runs.</summary>
    /// <param name="jobId">The id from the start.</param>
    /// <param name="expectedJobName">Cancels the job only when it has this name.</param>
    /// <param name="cancelToken">Cancels the database calls.</param>
    Task<CancelRequestResult> RequestCancelAsync(Guid jobId, string? expectedJobName = null, CancellationToken cancelToken = default);
}

/// <summary>What became of a request to cancel a job.</summary>
public enum CancelRequestResult
{
    /// <summary>The job runs on this server and was told to stop.</summary>
    CanceledOnThisNode,

    /// <summary>The job is marked as cancelled; the server that runs it stops it at its next check.</summary>
    Requested,

    /// <summary>No such job runs, or it runs on another server and <see cref="LongPollingJobsSettings.CancelWatchInterval"/> is off.</summary>
    NotRunning
}
