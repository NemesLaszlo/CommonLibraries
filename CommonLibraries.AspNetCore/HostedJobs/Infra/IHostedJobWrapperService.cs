using Microsoft.Extensions.Hosting;

namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

internal interface IHostedJobWrapperService : IHostedService
{
    string Name { get; }
    void Initialize();
}
