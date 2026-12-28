using System.Globalization;
using CommonLibraries.AspNetCore.Services.AppSettingsPatch;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using CommonLibraries.AspNetCore.Settings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace CommonLibraries;

public partial class CommonAppBuilder
{
    internal const string LogTemplate = "[{Timestamp:HH:mm:ss} {Level:u3} {RequestId}] {Message:lj} {NewLine}{Exception}";

    private static readonly Lock serverNameLock = new();

    /// <summary>Listens on these URLs.</summary>
    public void ConfigureListenUrls(params string[] urls) => builder.WebHost.UseUrls(urls);

    /// <summary>Listens on the URLs of the setting <c>HttpSettings:Urls</c>. Without it, ASP.NET Core's own settings apply.</summary>
    public void ConfigureListenUrls()
    {
        var settings = builder.Configuration.GetSection(HostSettings.Section).Get<HostSettings>();
        var urls = settings?.Urls?.Where(u => !string.IsNullOrWhiteSpace(u)).ToArray();
        if (urls is { Length: > 0 })
            ConfigureListenUrls(urls);
    }

    /// <summary>
    /// Logs with Serilog, set up by the section <c>Serilog</c>, or to the console when it names no target, and besides to every
    /// <c>ILogEventSink</c> among the services. Credentials in the URLs of requests are replaced, and <see cref="ILogHelperService"/>
    /// can change the levels while the application runs.
    /// </summary>
    public void ConfigureStandardLogging()
    {
        var levels = new LogHelperService(builder.Configuration);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton<ILogHelperService>(levels);
        builder.Host.UseSerilog((context, services, logger) =>
        {
            // What comes from the services goes first, so that it neither replaces the levels nor adds a value behind the redaction.
            readSettings(logger, context.Configuration, services.GetService<LogServer>() ?? new LogServer(LogServer.OfProcess(Environment.MachineName)));
            logger.ReadFrom.Services(services)
                .MinimumLevel.ControlledBy(levels.SwitchOf(LogChannel.Default))
                .MinimumLevel.Override(nameof(LogChannel.Microsoft), levels.SwitchOf(LogChannel.Microsoft))
                .MinimumLevel.Override(nameof(LogChannel.System), levels.SwitchOf(LogChannel.System))
                .Enrich.FromLogContext()
                .Enrich.With<RequestUrlRedactingEnricher>();
            // Not Exists(): that is true for an empty list too, and the application would then log nothing at all.
            if (!context.Configuration.GetSection("Serilog:WriteTo").GetChildren().Any())
                logger.WriteTo.Console(outputTemplate: LogTemplate, formatProvider: CultureInfo.InvariantCulture);
        }, preserveStaticLogger: true);
    }

    // The variable belongs to the whole process, which can have more than one application, as in tests.
    private static void readSettings(LoggerConfiguration logger, IConfiguration configuration, LogServer server)
    {
        lock (serverNameLock)
        {
            Environment.SetEnvironmentVariable(LogServer.Variable, server.Name);
            logger.ReadFrom.Configuration(configuration);
        }
    }

    /// <summary>
    /// Adds the settings that a new version brought to the user's <c>appsettings.json</c>, before it is read: names, comments
    /// and defaults come from a template, the values stay. A copy of the old file is kept next to it. When the file cannot be written, the new values are used from
    /// memory. Call it before anything reads the configuration.
    /// </summary>
    public void ConfigureAppSettingsPatch(PatchAppSettingsConfig? config = null)
    {
        config ??= new PatchAppSettingsConfig();
        var patch = new AppSettingsPatchService();
        builder.Services.AddSingleton<IAppSettingsPatchService>(patch);
        var (saved, content) = patch.Patch(builder.Environment.ContentRootPath, config);
        if (content == null)
            return;
        var sources = ((IConfigurationBuilder)builder.Configuration).Sources;
        var file = sources.OfType<JsonConfigurationSource>().FirstOrDefault(s => s.Path == config.SettingsFile);
        if (file == null)
            return;
        // Assigning a source loads it again.
        sources[sources.IndexOf(file)] = saved
            ? new JsonConfigurationSource
            {
                FileProvider = file.FileProvider,
                Path = config.SettingsFile,
                Optional = file.Optional,
                ReloadOnChange = file.ReloadOnChange,
                ReloadDelay = file.ReloadDelay,
                OnLoadException = file.OnLoadException
            }
            : new MemoryConfigurationSource { InitialData = AppSettingsPatchService.ReadSettings(content)! };
    }
}
