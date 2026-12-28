using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>Registers the page for the log files. Serilog writes them, see <see cref="LogFileTarget"/>.</summary>
internal static class LogFilesStartupExtensions
{
    public static void AddLogFiles(this IServiceCollection services)
    {
        // The files of this server
        services.AddSingleton(provider => new LogServer(provider.GetRequiredService<ServerName>().Value));
        services.AddSingleton<LogFileTarget>();
        services.AddSingleton<LogFileCheck>();

        // Those of servers that are gone
        services.AddSingleton<LogFileCleaner>();

        // The page
        services.AddSingleton<LogFileStore>();
        services.AddScoped<ILogFileService, LogFileService>();
        services.AddScoped<IStatusSource, LogFileStatus>();
    }

    /// <summary>Says in the log when there are no files, or when they are not as the page needs them. The application starts all the same.</summary>
    public static void InitializeLogFiles(this IServiceProvider services)
    {
        var log = services.GetRequiredService<ILogger<LogFileCheck>>();
        var target = services.GetRequiredService<LogFileTarget>();
        var check = services.GetRequiredService<LogFileCheck>();
        check.Run();
        switch (check.Off)
        {
            case LogFilesOff.NotConfigured:
                log.LogInformation("The page for log files is empty, because Serilog:WriteTo has no entry File with a path");
                return;
            case LogFilesOff.NoStandardLogging:
                log.LogWarning("There are no log files, because the application does not log with builder.Common().ConfigureStandardLogging()");
                return;
            case LogFilesOff.CannotWrite:
                log.LogWarning(check.Problem, "There are no log files, because {Folder} cannot be written. Name a folder in Serilog:WriteTo " +
                    "that the application may write into, for example a volume, or remove the entry File.", target.Folder);
                return;
        }

        if (check.IsNameTaken)
            log.LogWarning("Another process with the name {Server} has its log files in {Folder}. The two may write over each other. Give each " +
                "a name of its own in {Setting}.", services.GetRequiredService<ServerName>().Value, target.Folder,
                $"{ServerSettings.Section}:{nameof(ServerSettings.ServerName)}");
        if (!target.HasLineFormat)
            log.LogWarning("The page cannot search the log files, because the entry File in Serilog:WriteTo does not have the formatter " +
                "{Formatter}", $"{typeof(LogLineFormat).FullName}, {typeof(LogLineFormat).Assembly.GetName().Name}");
    }
}
