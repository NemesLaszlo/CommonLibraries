using CommonLibraries.AspNetCore.Health;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CommonLibraries;

/// <summary>Registers what <c>/health/ready</c> asks. Each feature can add checks of its own.</summary>
public class HealthServicesBuilder
{
    private static readonly TimeSpan timeout = TimeSpan.FromSeconds(5);

    // Below the second that Kubernetes waits for an answer by default: a cache that hangs must not make the whole answer late.
    private static readonly TimeSpan shortTimeout = TimeSpan.FromMilliseconds(800);

    internal HealthServicesBuilder(IServiceCollection services) => Services = services;

    /// <summary>The services of the application, for extension methods that add other checks.</summary>
    public IServiceCollection Services { get; }

    /// <summary>Adds something without which the server can do nothing. While it is away, the server gets no requests.</summary>
    /// <param name="name">The name in the answer.</param>
    public void AddCheck<T>(string name) where T : class, IHealthCheck => add<T>(name, HealthStatus.Unhealthy, timeout);

    /// <summary>
    /// Adds something that is reported as degraded while it is away. The server keeps its requests: all servers share it, so they would all
    /// go at once.
    /// </summary>
    /// <param name="name">The name in the answer.</param>
    public void AddOptionalCheck<T>(string name) where T : class, IHealthCheck => add<T>(name, HealthStatus.Degraded, shortTimeout);

    /// <summary>Adds the database, which the server needs.</summary>
    /// <typeparam name="TDb">The registered context.</typeparam>
    /// <typeparam name="TRow">A class of the context. The check reads from its table, which may be empty.</typeparam>
    public void AddDatabaseCheck<TDb, TRow>() where TDb : DbContext where TRow : class => AddCheck<DatabaseHealthCheck<TDb, TRow>>("database");

    /// <summary>Adds the registered <see cref="ICache"/>, without which the server is only slower.</summary>
    public void AddCacheCheck() => AddOptionalCheck<CacheHealthCheck>("cache");

    private void add<T>(string name, HealthStatus whenAway, TimeSpan limit) where T : class, IHealthCheck
    {
        Services.TryAddSingleton(TimeProvider.System);
        Services.TryAddSingleton<ReadyChecks>();
        Services.AddHealthChecks().AddCheck<T>(name, whenAway, [ReadyChecks.Tag], limit);
    }
}
