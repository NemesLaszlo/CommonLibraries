using CommonLibraries.Administration.Services.Status.Sources;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommonLibraries.Administration.Services.Status;

/// <summary>Registers the status page.</summary>
internal static class StatusStartupExtensions
{
    /// <summary>The order here is the order of the page. The other parts of the administration add their lines after these.</summary>
    public static void AddStatus(this IServiceCollection services)
    {
        // The page
        services.AddScoped<IStatusService, StatusService>();

        // How many requests this server has answered
        services.AddSingleton<RequestCounter>();
        services.AddSingleton<IStartupFilter, RequestCounterFilter>();

        // What it shows
        services.AddStatusSource<ApplicationStatus>();
        services.AddStatusSource<DatabaseStatus>();
        services.AddStatusSource<LoginStatus>();
        services.AddStatusSource<HealthCheckStatus>();
        services.AddStatusSource<JobStatus>();
    }

    /// <summary>Adds a class that gives lines. A second call for the same class does nothing.</summary>
    public static void AddStatusSource<TSource>(this IServiceCollection services) where TSource : class, IStatusSource
    {
        if (services.Any(s => s.ServiceType == typeof(TSource)))
            return;
        services.TryAddScoped<TSource>();
        services.AddSingleton(new StatusSourceType(typeof(TSource)));
    }
}
