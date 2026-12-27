using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

/// <summary>Holds the jobs back until the application says it is ready.</summary>
internal sealed class HostedJobInitService(ILogger<HostedJobInitService> log)
{
    private readonly Lock _gate = new();
    private readonly List<IHostedJobWrapperService> _waiting = [];
    private readonly HashSet<Type> _ready = [];
    private bool _initialized;

    public void Initialize()
    {
        IHostedJobWrapperService[] jobs;
        lock (_gate)
        {
            _initialized = true;
            jobs = [.. _waiting];
            _waiting.Clear();
        }
        foreach (var job in jobs)
            initialize(job);
    }

    /// <summary>Starts one job of a library that knows itself when it is ready. The others go on waiting for the application.</summary>
    public void Initialize<TJob>()
    {
        IHostedJobWrapperService[] jobs;
        lock (_gate)
        {
            _ready.Add(typeof(TJob));
            jobs = [.. _waiting.Where(job => job.JobType == typeof(TJob))];
            _waiting.RemoveAll(jobs.Contains);
        }
        foreach (var job in jobs)
            initialize(job);
    }

    public void AddService(IHostedJobWrapperService job)
    {
        lock (_gate)
            if (!_initialized && !_ready.Contains(job.JobType))
            {
                _waiting.Add(job);
                return;
            }
        initialize(job);
    }

    private void initialize(IHostedJobWrapperService job)
    {
        log.LogInformation("Initializing hosted job: {Job}", job.Name);
        job.Initialize();
    }
}
