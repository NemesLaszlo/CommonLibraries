using Microsoft.Extensions.Hosting;

namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

internal interface IHostedJobWrapperService : IHostedService
{
    string Name { get; }

    /// <summary>The type the job was registered as.</summary>
    Type JobType { get; }

    void Initialize();
}
