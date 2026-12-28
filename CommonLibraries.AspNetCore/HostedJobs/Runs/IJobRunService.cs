namespace CommonLibraries.AspNetCore.HostedJobs.Runs;

/// <summary>Lets one server do the work of a scheduled job that all of them have.</summary>
public interface IJobRunService
{
    /// <summary>
    /// Takes the job, unless a server took it less than nine tenths of an interval ago. Call it at the start of <c>Run</c> of an
    /// <see cref="IHostedJob{T}"/>, and end there when the answer is false. The first call ever takes the job.
    /// </summary>
    /// <remarks>When the work then fails or its server dies, nobody takes it over: the next run has to find what is left.</remarks>
    /// <param name="job">The name of the job, at most 100 characters.</param>
    /// <param name="settings">The settings of the job. The interval must be the same on every server.</param>
    /// <param name="cancelToken">Stops it.</param>
    /// <returns>True when this server has to do the work.</returns>
    Task<bool> TryClaimAsync(string job, HostedJobSettings settings, CancellationToken cancelToken = default);
}
