using Microsoft.Extensions.Hosting;

namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

internal interface IHostedJobWrapperService : IHostedService
{
    string Name { get; }

    /// <summary>The type the job was registered as.</summary>
    Type JobType { get; }

    void Initialize();

    /// <summary>What it does at the moment, and how its last run ended.</summary>
    HostedJobStatus GetStatus();
}
