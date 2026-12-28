using System.Collections.Concurrent;

namespace CommonLibraries.AspNetCore.LongPollingJobs;

/// <summary>The jobs that run on this server, with the way to cancel them.</summary>
internal sealed class RunningJobs
{
    // Without a token source, the work of the job has ended.
    private readonly ConcurrentDictionary<Guid, (string? Name, CancellationTokenSource? Cancel)> _jobs = new();

    public void Add(Guid id, string? name, CancellationTokenSource cancel) => _jobs[id] = (name, cancel);

    /// <summary>
    /// The work has ended, so nobody can cancel it any more. The job stays here until its end is stored: until then the database says that
    /// it runs, and a request would mark it as cancelled there.
    /// </summary>
    public void End(Guid id) => _jobs[id] = (null, null);

    public void Remove(Guid id) => _jobs.TryRemove(id, out _);

    /// <returns>What became of the request, or null when the job is not here.</returns>
    public CancelRequestResult? Cancel(Guid id, string? expectedName)
    {
        if (!_jobs.TryGetValue(id, out var job))
            return null;
        if (job.Cancel == null || (expectedName != null && expectedName != job.Name))
            return CancelRequestResult.NotRunning;
        try
        {
            job.Cancel.Cancel();
            return CancelRequestResult.CanceledOnThisNode;
        }
        catch (ObjectDisposedException)
        {
            // It ended in this moment.
            return CancelRequestResult.NotRunning;
        }
    }
}
