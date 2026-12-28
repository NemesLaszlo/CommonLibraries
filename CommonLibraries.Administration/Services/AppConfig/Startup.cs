using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Administration.Jobs;
using CommonLibraries.Administration.Services.AppConfig.LogLevels;
using CommonLibraries.Administration.Services.AppConfig.Logo;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.HostedJobs.Infra;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>Registers and starts the settings that administrators change.</summary>
internal static class AppConfigStartupExtensions
{
    public static void AddAppConfig(this IServiceCollection services, IConfigurationManager configuration, SettingFields fields)
    {
        // The page
        services.AddSingleton(fields);
        services.AddScoped<IAppConfigService, AppConfigService>();
        services.AddScoped<IStatusSource, AppConfigStatus>();
        services.AddChecked<AppConfigSettings>(configuration, AppConfigSettings.Section);

        // The logo
        services.AddScoped<LogoService>();
        services.AddScoped<ILogoService>(provider => provider.GetRequiredService<LogoService>());
        services.AddScoped<IApplicationLogoService>(provider => provider.GetRequiredService<LogoService>());

        // The saved settings in the configuration of this node
        services.AddSingleton(new AppConfigProvider(configuration));
        services.AddSingleton<AppConfigLoader>();
        services.AddSingleton<IAppLogLevelService, AppLogLevelService>();

        // Multi-node installations: settings that were saved on another node
        services.Configure<ConfigSyncSettings>(configuration.GetSection(ConfigSyncSettings.Section));
        services.Common().AddHostedJob<AppConfigRefreshJob, ConfigSyncSettings>();

        // The name and the links of the application
        fields.Add<ApplicationSettings>(ApplicationSettings.Section, s => s.Name, s => s.PrivacyUrl, s => s.TermsUrl, s => s.ContactUrl);
        services.AddOptions<ApplicationSettings>().PostConfigure<ApplicationName>((settings, application) =>
        {
            if (settings.Name.Length == 0)
                settings.Name = application.Value.Cut(ApplicationSettings.NameLength);
        });
    }

    /// <summary>Runs after the migration, before anything else of the administration.</summary>
    public static async Task InitializeAppConfigAsync(this IServiceProvider services, CancellationToken cancelToken)
    {
        // These depend on what the application uses.
        var fields = services.GetRequiredService<SettingFields>();
        if (services.GetRequiredService<IOptions<LoginSettings>>().Value.Local.Enabled)
            fields.AddRegistration();
        if (services.GetRequiredService<IAppLogLevelService>().CanChange)
            fields.AddLogLevels();
        fields.CheckDefaults();

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAdministrationDbContext>();
            await db.AddVersionAsync(services.GetRequiredService<TimeProvider>(), cancelToken);
        }
        await services.GetRequiredService<AppConfigLoader>().StartAsync(cancelToken);

        // The tables are there, so this job does not have to wait for InitializeHostedJobs.
        services.GetRequiredService<HostedJobInitService>().Initialize<AppConfigRefreshJob>();
    }

    /// <summary>Binds a settings class that stays in the file. A value that breaks a rule stops the start.</summary>
    public static void AddChecked<TSettings>(this IServiceCollection services, IConfiguration configuration, string section)
        where TSettings : class =>
        services.AddChecked<TSettings>(configuration, new SettingGroup(section, typeof(TSettings), [])).ValidateOnStart();

    /// <summary>Binds a settings class. A value that breaks a rule is refused where it is read.</summary>
    public static OptionsBuilder<TSettings> AddChecked<TSettings>(this IServiceCollection services, IConfiguration configuration, SettingGroup group)
        where TSettings : class
    {
        services.AddSingleton<IValidateOptions<TSettings>>(new SettingsValidator<TSettings>(group));
        return services.AddOptions<TSettings>().Bind(configuration.GetSection(group.Section));
    }
}
