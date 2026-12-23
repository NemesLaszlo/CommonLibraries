using System.Collections.Concurrent;

namespace CommonLibraries.AspNetCore.LongPollingJobs;

/// <summary>The jobs that run on this server, with the way to cancel them.</summary>
internal sealed class RunningJobs
{
    private readonly ConcurrentDictionary<Guid, (string? Name, CancellationTokenSource Cancel)> _jobs = new();

    public void Add(Guid id, string? name, CancellationTokenSource cancel) => _jobs[id] = (name, cancel);

    public void Remove(Guid id) => _jobs.TryRemove(id, out _);

    public bool TryCancel(Guid id, string? expectedName)
    {
        if (!_jobs.TryGetValue(id, out var job) || (expectedName != null && expectedName != job.Name))
            return false;
        try
        {
            job.Cancel.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            // It ended in this moment.
            return false;
        }
    }
}
