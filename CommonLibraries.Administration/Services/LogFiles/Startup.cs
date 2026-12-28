using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Core;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>Registers the log files.</summary>
internal static class LogFilesStartupExtensions
{
    public static void AddLogFiles(this IServiceCollection services, IConfiguration configuration, string? folder)
    {
        services.AddSingleton(new LogFolder(folder));
        services.AddChecked<LogFileSettings>(configuration, LogFileSettings.Section);
        services.AddSingleton<LogFileName>();
        services.AddSingleton<LogFileWriter>();
        // ConfigureStandardLogging asks for it when it makes the logger.
        services.AddSingleton<ILogEventSink>(provider => provider.GetRequiredService<LogFileWriter>().Open());
        services.AddSingleton<LogFileStore>();
        services.AddScoped<ILogFileService, LogFileService>();
        services.AddScoped<IStatusSource, LogFileStatus>();
    }

    /// <summary>Runs after the migration, when the settings are complete. Warns when there are no log files although there should be.</summary>
    public static void InitializeLogFiles(this IServiceProvider services)
    {
        // Makes the logger, and with it the file.
        var log = services.GetRequiredService<ILogger<LogFileWriter>>();
        var writer = services.GetRequiredService<LogFileWriter>();
        if (writer.Off == LogFilesOff.CannotWrite)
            log.LogWarning(writer.Problem, "Log files are off, because {Folder} cannot be written. Give the application a folder that it may " +
                "write into, for example a volume, or set {Setting} to false.", writer.Folder,
                $"{LogFileSettings.Section}:{nameof(LogFileSettings.Enabled)}");
        else if (writer.HasNoTurns)
            log.LogWarning("In {Folder}, processes cannot take turns: it has no locks for files, or the .lock file there belongs to another " +
                "account. Two processes with the same {Setting} would lose lines of the log files.", writer.Folder,
                $"{ServerSettings.Section}:{nameof(ServerSettings.ServerName)}");
        else if (writer.Off == LogFilesOff.NoStandardLogging)
            log.LogWarning("Log files are off, because the application does not log with builder.Common().ConfigureStandardLogging().");
    }
}
