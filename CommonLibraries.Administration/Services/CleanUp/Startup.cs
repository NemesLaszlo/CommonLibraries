using CommonLibraries.Administration.Jobs;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.HostedJobs.Infra;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Services.CleanUp;

/// <summary>Registers and starts the clean-up.</summary>
internal static class CleanUpStartupExtensions
{
    public static void AddCleanUp(this IServiceCollection services, IConfiguration configuration)
    {
        // What is deleted
        services.AddScoped<ICleanUpService, CleanUpService>();

        // When
        services.Configure<CleanUpSettings>(configuration.GetSection(CleanUpSettings.Section));
        services.Common().AddHostedJob<CleanUpJob, CleanUpSettings>();
    }

    /// <summary>Runs after the saved settings are loaded, because administrators can change how long something is kept.</summary>
    public static void InitializeCleanUp(this IServiceProvider services) =>
        services.GetRequiredService<HostedJobInitService>().Initialize<CleanUpJob>();
}
