using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.Settings;

/// <summary>Registers and starts the settings that administrators change.</summary>
internal static class SettingsStartup
{
    public static void AddSettingsPage(this IServiceCollection services, IConfiguration configuration, SettingFields fields)
    {
        services.AddSingleton(fields);
        services.AddChecked<SettingsPageSettings>(configuration, SettingsPageSettings.Section);
        fields.Add<ApplicationSettings>(ApplicationSettings.Section, s => s.Name, s => s.PrivacyUrl, s => s.TermsUrl, s => s.ContactUrl);
        services.AddOptions<ApplicationSettings>().PostConfigure<ApplicationName>((settings, application) =>
        {
            if (settings.Name.Length == 0)
                settings.Name = application.Value.Cut(ApplicationSettings.NameLength);
        });
    }

    /// <summary>Runs after the migration, before anything else of the administration.</summary>
    public static Task InitializeSettingsPageAsync(this IServiceProvider services, CancellationToken cancelToken)
    {
        cancelToken.ThrowIfCancellationRequested();
        services.GetRequiredService<SettingFields>().CheckDefaults();
        return Task.CompletedTask;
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
