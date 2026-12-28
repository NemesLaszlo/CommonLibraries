using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CommonLibraries.AspNetCore.Health;

/// <summary>Reads from a table. A plain connection would also succeed on an empty database, and SQLite would create one.</summary>
internal sealed class DatabaseHealthCheck<TDb, TRow>(TDb db) : IHealthCheck where TDb : DbContext where TRow : class
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await db.Set<TRow>().AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
