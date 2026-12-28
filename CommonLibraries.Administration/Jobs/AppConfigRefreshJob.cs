using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.HostedJobs;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Jobs;

/// <summary>Brings settings that were saved on another node to this one.</summary>
internal sealed class AppConfigRefreshJob(IOptionsMonitor<ConfigSyncSettings> sync, AppConfigLoader loader) : IHostedJob<ConfigSyncSettings>
{
    public string Name => "ConfigSync";

    public IOptionsMonitor<ConfigSyncSettings> GetSettings() => sync;

    public Task Run(ConfigSyncSettings settings, IServiceProvider services, CancellationToken cancelToken) => loader.RefreshAsync(cancelToken);
}
