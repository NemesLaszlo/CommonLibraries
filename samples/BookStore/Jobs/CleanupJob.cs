using BookStore.Database;
using CommonLibraries.AspNetCore.HostedJobs;
using CommonLibraries.AspNetCore.LongPollingJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookStore.Jobs;

public class CleanupJobSettings : HostedJobSettings
{
    public TimeSpan KeepFor { get; set; } = TimeSpan.FromDays(30);
}

/// <summary>Deletes the records of old imports. The schedule is in <c>appsettings.json</c>.</summary>
public class CleanupJob(IOptionsMonitor<CleanupJobSettings> settings, ILogger<CleanupJob> log) : IHostedJob<CleanupJobSettings>
{
    public string Name => "Cleanup";

    public IOptionsMonitor<CleanupJobSettings> GetSettings() => settings;

    public async Task Run(CleanupJobSettings settings, IServiceProvider services, CancellationToken cancelToken)
    {
        var before = DateTime.UtcNow - settings.KeepFor;
        var deleted = await services.GetRequiredService<BookStoreDbContext>().LongPollingJobs
            .Where(j => j.Status != LongPollingJobStatus.Running && j.Started < before)
            .ExecuteDeleteAsync(cancelToken);
        log.LogInformation("{Count} old imports deleted", deleted);
    }
}
