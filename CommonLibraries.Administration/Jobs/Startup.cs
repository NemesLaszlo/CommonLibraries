using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Jobs;

/// <summary>Registers and starts the clean-up.</summary>
internal static class CleanUpStartupExtensions
{
    public static void AddCleanUp(this CommonServicesBuilder builder, IConfiguration configuration) =>
        builder.Services.Configure<CleanUpSettings>(configuration.GetSection(CleanUpSettings.Section));

    /// <summary>Runs after the migration, when the settings are complete.</summary>
    public static void InitializeCleanUp(this IServiceProvider services)
    {
    }
}
