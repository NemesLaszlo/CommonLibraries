using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CommonLibraries.AspNetCore.Health;

/// <summary>Asks the cache for a value that nobody stores.</summary>
internal sealed class CacheHealthCheck(ICache cache) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        // Some caches wait for their server longer than the token says.
        await cache.GetArrayAsync<string>("health-check", cancellationToken).WaitAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
