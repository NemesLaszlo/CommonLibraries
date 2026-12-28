using CommonLibraries.AspNetCore.Health;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace CommonLibraries;

public partial class CommonServicesBuilder
{
    /// <summary>Registers what <c>/health/ready</c> asks. <see cref="HealthEndpoints.MapHealth"/> adds the address.</summary>
    public HealthServicesBuilder Health => new(services);
}

/// <summary>Extension methods for the endpoints that tell the state of a server.</summary>
public static class HealthEndpoints
{
    private static readonly string[] methods = [HttpMethods.Get, HttpMethods.Head];

    /// <summary>
    /// <c>/health/live</c>: the process answers, so it must not be restarted. <c>/health/ready</c>: what the server needs answers too, so it
    /// may get requests. Both need no login. The reason of a failure is in the log only.
    /// </summary>
    public static IEndpointConventionBuilder MapHealth(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/health").AllowAnonymous();
        group.MapMethods("/live", methods, context => writeAsync(context, HealthStatus.Healthy, []));
        group.MapMethods("/ready", methods, writeReadinessAsync);
        return group;
    }

    private static async Task writeReadinessAsync(HttpContext context)
    {
        var isStopping = context.RequestServices.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested;
        if (isStopping)
        {
            await writeAsync(context, HealthStatus.Unhealthy, []);
            return;
        }

        var checks = context.RequestServices.GetService<ReadyChecks>();
        if (checks == null) // the application needs nothing
        {
            await writeAsync(context, HealthStatus.Healthy, []);
            return;
        }

        var report = await checks.RunAsync().WaitAsync(context.RequestAborted);
        await writeAsync(context, report.Status, report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()));
    }

    private static Task writeAsync(HttpContext context, HealthStatus status, Dictionary<string, string> checks)
    {
        context.Response.StatusCode = status == HealthStatus.Unhealthy ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(new { Status = status.ToString(), Checks = checks });
    }
}
