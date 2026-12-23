using CommonLibraries.AspNetCore.LongPollingJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommonLibraries;

public partial class CommonServicesBuilder
{
    /// <summary>
    /// Registers <see cref="ILongPollingJobService{TError}"/>. Needs the filters of <c>AddMvcFilters</c>, which turn errors into
    /// responses, and the table of <see cref="LongPollingJobInfo"/> in the database.
    /// </summary>
    /// <typeparam name="TError">The application's error codes.</typeparam>
    /// <typeparam name="TDbContext">The registered context that stores the jobs.</typeparam>
    public void AddLongPollingJobs<TError, TDbContext>(Action<LongPollingJobsSettings>? configure = null)
        where TError : struct, Enum where TDbContext : class, ILongPollingJobsDbContext
    {
        services.Configure(configure ?? (_ => { }));
        services.TryAddSingleton<RunningJobs>();
        services.AddTransient<ILongPollingJobService<TError>, LongPollingJobService<TError, TDbContext>>();
    }
}
