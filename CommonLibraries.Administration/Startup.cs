using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Administration;
using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using CommonLibraries.Administration.Jobs;
using CommonLibraries.Administration.Services;
using CommonLibraries.Administration.Services.ApiErrors;
using CommonLibraries.Administration.Services.Audit;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Services.Settings;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.Filters;
using CommonLibraries.AspNetCore.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CommonLibraries;

/// <summary>Registers and starts the administration.</summary>
public static class AdministrationStartupExtensions
{
    /// <summary>
    /// Registers the audit, the API errors, the log files, the status and the settings that administrators change, with the settings of
    /// the section <c>Administration</c> and endpoints below <c>/api/administration</c>. Goes after <c>AddAccounts</c>. Needs the filters
    /// of <c>AddMvcFilters</c>, which turn errors into responses, the tables of <see cref="IAdministrationDbContext"/> in the
    /// database, and the permissions <c>AuditReader</c>, <c>ErrorAuditReader</c>, <c>LogFilesReader</c> and <c>StatusReader</c> among
    /// those given to <c>AddAccounts</c>.
    /// </summary>
    /// <typeparam name="TError">The application's error codes.</typeparam>
    /// <typeparam name="TDbContext">The registered context that stores the accounts and the administration.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="configuration">The configuration of the application. The saved settings are added to it.</param>
    /// <param name="logFolder">
    /// The folder for the log files, or null to write none, whatever the settings say. Give null in a command: it would write into the
    /// file of the application that runs beside it.
    /// </param>
    /// <param name="mapError">Gives every <see cref="AdministrationError"/> a code of the application.</param>
    /// <param name="configure">Adds the application's own audit kinds, settings, status lines and the store of the logo.</param>
    /// <exception cref="ArgumentException">
    /// A permission is missing, or something that the application adds cannot be used; the message says why.
    /// </exception>
    /// <exception cref="InvalidOperationException">An error has no code, or <c>AddAccounts</c> was not called before.</exception>
    public static void AddAdministration<TError, TDbContext>(this CommonServicesBuilder builder, IConfigurationManager configuration,
        string? logFolder, Func<AdministrationError, TError> mapError, Action<AdministrationBuilder>? configure = null)
        where TError : struct, Enum where TDbContext : class, IAdministrationDbContext, IAccountsDbContext
    {
        var services = builder.Services;
        var permissions = services.LastOrDefault(s => s.ServiceType == typeof(AppPermissions))?.ImplementationInstance as AppPermissions
            ?? throw new InvalidOperationException("The administration needs the accounts: call AddAccounts before AddAdministration.");
        permissions.Require(AdministrationPermissions.All);
        var kinds = new AuditKinds();
        var fields = new SettingFields(services, configuration);
        services.AddSingleton<IAdministrationErrors>(new AdministrationErrors<TError>(mapError));
        services.AddScoped<IAdministrationDbContext>(provider => provider.GetRequiredService<TDbContext>());
        services.TryAddSingleton(TimeProvider.System);
        services.AddChecked<ServerSettings>(configuration, ServerSettings.Section);
        services.AddSingleton<ServerName>();
        services.AddSingleton<AdministrationStart>();
        services.AddHostedService(provider => provider.GetRequiredService<AdministrationStart>());
        services.AddControllers().ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new AdministrationControllerProvider()));
        services.AddSettingsPage(configuration, fields);
        services.AddAudit(kinds, fields);
        services.AddApiErrors(fields);
        services.AddLogFiles(configuration, logFolder);
        services.AddStatus();
        builder.AddCleanUp(configuration);
        configure?.Invoke(new AdministrationBuilder(services, kinds, fields));
    }

    /// <summary>
    /// Loads the settings that administrators saved, which win over the file and the environment from here on, and starts the clean-up.
    /// Call it after the migration and before the first request. Several servers may do it at the same time. A command does not call it.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A step of the registration is missing, or a setting has the wrong form, such as a text for a number.
    /// </exception>
    /// <exception cref="OptionsValidationException">A setting in the file or the environment breaks its rule.</exception>
    public static async Task InitializeAdministrationAsync(this IServiceProvider services, CancellationToken cancelToken = default)
    {
        if (services.GetService<RequestFilterSettings>()?.SystemFilters.Contains(SystemFilter.ExceptionHandling) != true)
            throw new InvalidOperationException("Errors of the administration would not become responses: call AddMvcFilters, and keep its " +
                "filter ExceptionHandling.");
        await services.InitializeSettingsPageAsync(cancelToken);
        services.InitializeLogFiles();
        services.InitializeCleanUp();
        services.GetRequiredService<AdministrationStart>().IsInitialized = true;
    }
}
