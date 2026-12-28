using CommonLibraries.Administration.Services.Settings;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>Registers the log files.</summary>
internal static class LogFilesStartup
{
    public static void AddLogFiles(this IServiceCollection services, IConfiguration configuration, string? folder)
    {
        services.AddSingleton(new LogFolder(folder));
        services.AddChecked<LogFileSettings>(configuration, LogFileSettings.Section);
    }

    /// <summary>Runs after the migration, when the settings are complete.</summary>
    public static void InitializeLogFiles(this IServiceProvider services)
    {
    }
}
