using CommonLibraries.Administration.Models.Status;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CommonLibraries.Administration.Services.Status.Sources;

/// <summary>
/// The health checks of the application, when it has some. Their descriptions and exceptions are not shown, because these can have
/// addresses of servers in them.
/// </summary>
internal sealed class HealthCheckStatus(HealthCheckService? checks = null) : IStatusSource
{
    public async Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken)
    {
        if (checks == null)
            return [];
        var report = await checks.CheckHealthAsync(cancelToken);
        return [.. report.Entries.Select(e => StatusLine.Text("Health", "Check", $"{e.Value.Status}", stateOf(e.Value.Status)) with { Subject = e.Key })];
    }

    private static StatusState stateOf(HealthStatus status) => status switch
    {
        HealthStatus.Healthy => StatusState.Ok,
        HealthStatus.Degraded => StatusState.Warning,
        _ => StatusState.Error
    };
}
