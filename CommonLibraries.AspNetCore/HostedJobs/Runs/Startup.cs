using CommonLibraries.AspNetCore.HostedJobs.Runs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommonLibraries;

public partial class CommonServicesBuilder
{
    /// <summary>
    /// Registers <see cref="IJobRunService"/>, with which one of several servers does the work of a scheduled job. Each feature with such a
    /// job can call it.
    /// </summary>
    /// <typeparam name="TDb">The registered context with the table.</typeparam>
    public void AddJobRuns<TDb>() where TDb : class, IJobRunDbContext
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IJobRunDbContext>(s => s.GetRequiredService<TDb>());
        services.TryAddSingleton<IJobRunService, JobRunService>();
    }
}
