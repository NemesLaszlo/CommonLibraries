using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

/// <summary>Holds the jobs back until the application says it is ready.</summary>
internal sealed class HostedJobInitService(ILogger<HostedJobInitService> log)
{
    private readonly Lock _gate = new();
    private readonly List<IHostedJobWrapperService> _waiting = [];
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

    public void AddService(IHostedJobWrapperService job)
    {
        lock (_gate)
            if (!_initialized)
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
