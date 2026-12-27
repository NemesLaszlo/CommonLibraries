using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Endpoints;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries;

/// <summary>Registers accounts and login.</summary>
public static class AccountsServicesBuilderExtensions
{
    /// <summary>
    /// Registers accounts and login, with the settings of the section <c>LoginSettings</c> and endpoints below
    /// <c>/api/account</c>. Needs the filters of <c>AddMvcFilters</c>, which turn errors into responses, and the tables of
    /// <see cref="IAccountsDbContext"/> in the database.
    /// </summary>
    /// <typeparam name="TError">The application's error codes.</typeparam>
    /// <typeparam name="TDbContext">The registered context that stores the accounts.</typeparam>
    /// <typeparam name="TRegistration">The application's own fields of a registration, such as a birth date.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="configuration">The configuration of the application.</param>
    /// <param name="configure">Connects the accounts with the application. <c>MapErrors</c> and <c>Roles</c> are needed.</param>
    /// <exception cref="InvalidOperationException">An error has no code, or the roles are missing or not usable.</exception>
    public static void Add<TError, TDbContext, TRegistration>(this AccountsServicesBuilder builder, IConfiguration configuration,
        Action<AccountsBuilder<TError, TRegistration>> configure)
        where TError : struct, Enum where TDbContext : class, IAccountsDbContext where TRegistration : class
    {
        var services = builder.Services;
        var accounts = new AccountsBuilder<TError, TRegistration>(services);
        configure(accounts);
        services.AddSingleton(accounts.BuildErrors());
        services.AddSingleton(accounts.BuildSetup());
        services.AddScoped<IAccountsDbContext>(provider => provider.GetRequiredService<TDbContext>());
        services.AddScoped<AccountMail>();
        services.AddSingleton<PublicAddress>();
        services.AddSingleton<ForwardedRequests>();
        services.AddSingleton<IValidateOptions<LoginSettings>, LoginSettingsValidator>();
        services.AddOptions<LoginSettings>().Bind(configuration.GetSection(LoginSettings.Section)).ValidateOnStart();
        services.AddControllers()
            .AddApplicationPart(typeof(AccountControllers).Assembly)
            .ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new AccountControllers()));
    }
}

/// <summary>Starts accounts and login.</summary>
public static class AccountsStartupExtensions
{
    /// <summary>
    /// Prepares the tables. Call it after the migration and before the first request. Several servers may do it at the same time.
    /// </summary>
    /// <exception cref="OptionsValidationException">Settings are missing or contradict each other.</exception>
    public static async Task InitializeAccountsAsync(this IServiceProvider services, CancellationToken cancelToken = default)
    {
        // Reading the settings checks them.
        _ = services.GetRequiredService<IOptions<LoginSettings>>().Value;
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IAccountsDbContext>();
        if (await db.AccountStates.AnyAsync(s => s.Key == AccountState.Administrators, cancelToken))
            return;
        db.AccountStates.Add(new AccountState { Key = AccountState.Administrators, Changed = DateTime.UtcNow });
        try
        {
            await db.SaveChangesAsync(cancelToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // Another server was faster.
        }
    }

    /// <summary>
    /// Takes the addresses of the caller and of the site from the proxies in <c>LoginSettings:TrustedProxies</c>. Goes first in
    /// the pipeline, before <c>UseRouting</c>, so everything after it sees the real addresses.
    /// </summary>
    /// <exception cref="OptionsValidationException">Settings are missing or contradict each other.</exception>
    public static IApplicationBuilder UseAccounts(this IApplicationBuilder app)
    {
        app.ApplicationServices.GetRequiredService<ForwardedRequests>().Use(app);
        // The check of requests from other sites goes here: it needs the real address of the site.
        return app;
    }
}
