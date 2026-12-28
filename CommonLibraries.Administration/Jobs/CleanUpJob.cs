using CommonLibraries.Administration.Services.CleanUp;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.HostedJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Jobs;

/// <summary>Deletes what the administration has kept long enough.</summary>
internal sealed class CleanUpJob(IOptionsMonitor<CleanUpSettings> cleanUp) : IHostedJob<CleanUpSettings>
{
    public string Name => "Administration clean-up";

    public IOptionsMonitor<CleanUpSettings> GetSettings() => cleanUp;

    public Task Run(CleanUpSettings settings, IServiceProvider services, CancellationToken cancelToken) =>
        services.GetRequiredService<ICleanUpService>().RunAsync(cancelToken);
}
