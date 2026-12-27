using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Endpoints;
using CommonLibraries.Accounts.Requests;
using CommonLibraries.Accounts.Sessions;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.AspNetCore.HostedJobs.Infra;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries;

/// <summary>Registers and starts accounts and login.</summary>
public static class AccountsStartup
{
    /// <summary>
    /// Registers accounts and login, with the settings of the section <c>LoginSettings</c> and endpoints below
    /// <c>/api/account</c>. Needs <c>AddBaseServices</c>, the filters of <c>AddMvcFilters</c>, which turn errors into responses,
    /// and the tables of <see cref="IAccountsDbContext"/> in the database.
    /// </summary>
    /// <typeparam name="TError">The application's error codes.</typeparam>
    /// <typeparam name="TDbContext">The registered context that stores the accounts.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="configuration">The configuration of the application.</param>
    /// <param name="applicationName">
    /// The name of the application, the same on all its servers. The session cookie is named after it, and only an application of
    /// this name can read the cookie: another name signs everybody out.
    /// </param>
    /// <param name="mapError">Gives every <see cref="AccountError"/> a code of the application.</param>
    /// <param name="roles">The roles of the application.</param>
    /// <param name="configure">Adds what not every application has: its own fields, emails, the logins of a company.</param>
    /// <exception cref="ArgumentException">The name cannot be used.</exception>
    /// <exception cref="InvalidOperationException">An error has no code, or the certificate for the keys cannot be used.</exception>
    public static void AddAccounts<TError, TDbContext>(this CommonServicesBuilder builder, IConfiguration configuration, string applicationName,
        Func<AccountError, TError> mapError, AccountRoles roles, Action<AccountsBuilder>? configure = null)
        where TError : struct, Enum where TDbContext : class, IAccountsDbContext
    {
        var services = builder.Services;
        services.AddSingleton(new ApplicationName(applicationName));
        services.AddSingleton<IAccountErrors>(new AccountErrors<TError>(mapError));
        services.AddSingleton(roles);
        services.AddScoped<IAccountsDbContext>(provider => provider.GetRequiredService<TDbContext>());
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<MailLinks>();
        services.AddSingleton<AccountsStart>();
        services.AddHostedService(provider => provider.GetRequiredService<AccountsStart>());
        services.AddSingleton<IValidateOptions<LoginSettings>, LoginSettingsValidator>();
        services.AddOptions<LoginSettings>().Bind(configuration.GetSection(LoginSettings.Section)).ValidateOnStart();
        services.AddControllers()
            .AddApplicationPart(typeof(AccountControllers).Assembly)
            .ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new AccountControllers()));
        addRequestChecks(services);
        addSessions(services);
        addProtectionKeys(services, configuration, applicationName);
        services.Configure<CleanUpSettings>(configuration.GetSection(CleanUpSettings.Section));
        builder.AddHostedJob<CleanUpJob, CleanUpSettings>();
        configure?.Invoke(new AccountsBuilder(services));
    }

    /// <summary>
    /// Prepares the tables and the keys that protect cookies, and starts the clean-up. Call it after the migration and before the
    /// first request. Several servers may do it at the same time.
    /// </summary>
    /// <exception cref="OptionsValidationException">Settings are missing or contradict each other.</exception>
    public static async Task InitializeAccountsAsync(this IServiceProvider services, CancellationToken cancelToken = default)
    {
        // Reading the settings checks them.
        _ = services.GetRequiredService<IOptions<LoginSettings>>().Value;
        await using (var scope = services.CreateAsyncScope())
            await addAdministratorsRowAsync(scope.ServiceProvider.GetRequiredService<IAccountsDbContext>(), cancelToken);
        // Reads the keys, or makes the first one. Without them, the start stops here and not at the first sign-in.
        services.GetRequiredService<IDataProtectionProvider>().CreateProtector(nameof(InitializeAccountsAsync)).Protect([]);
        // The tables are there, so this job does not have to wait for InitializeHostedJobs.
        services.GetRequiredService<HostedJobInitService>().Initialize<CleanUpJob>();
        services.GetRequiredService<AccountsStart>().IsInitialized = true;
    }

    /// <summary>
    /// Takes the addresses of the caller and of the site from the proxies in <c>LoginSettings:TrustedProxies</c>, and refuses what
    /// pages of other sites send with the user's cookie. Goes first in the pipeline, before <c>UseSecurityHeaders</c> and
    /// <c>UseRouting</c>, so everything after it sees the real addresses; only <c>UsePathBase</c> goes before it. A refused request
    /// gets the security headers too, those that were registered with <c>AddSecurityHeaders</c>.
    /// </summary>
    /// <exception cref="OptionsValidationException">Settings are missing or contradict each other.</exception>
    public static void UseAccounts(this CommonInitBuilder builder)
    {
        var services = builder.Application.ApplicationServices;
        services.GetRequiredService<ForwardedRequests>().Use(builder.Application);
        services.GetRequiredService<OriginCheck>().Use(builder.Application);
        services.GetRequiredService<AccountsStart>().IsUsed = true;
    }

    private static void addRequestChecks(IServiceCollection services)
    {
        services.AddSingleton<PublicAddress>();
        services.AddSingleton<ForwardedRequests>();
        services.AddSingleton<ErrorResponses>();
        services.AddSingleton<OriginCheck>();
        services.AddSingleton<MatcherPolicy, SameOriginPolicy>();
        services.AddScoped<IAuthorizationHandler, ProfileCheck>();
    }

    private static void addSessions(IServiceCollection services)
    {
        services.AddSingleton<SessionStore>();
        services.AddSingleton<SessionCookie>();
        services.AddScoped<AccountSessions>();
        services.AddAuthentication(SignedInUser.Scheme).AddCookie(SignedInUser.Scheme);
        services.AddOptions<CookieAuthenticationOptions>(SignedInUser.Scheme)
            .Configure<SessionStore, SessionCookie, ErrorResponses>((options, store, cookie, responses) =>
            {
                options.SessionStore = store;
                options.CookieManager = cookie;
                // The database says when a session ends, and SessionStore moves that.
                options.SlidingExpiration = false;
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.Path = "/";
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Events.OnRedirectToLogin = redirect =>
                    responses.WriteAsync(redirect.HttpContext, AccountError.NotSignedIn, "Sign in first");
                options.Events.OnRedirectToAccessDenied = redirect => ProfileCheck.Refused(redirect.HttpContext)
                    ? responses.WriteAsync(redirect.HttpContext, AccountError.ProfileIncomplete, "The profile is not complete")
                    : responses.WriteAsync(redirect.HttpContext, AccountError.NotAllowed, "This is not allowed");
            });

        // Does nothing in an application without SignalR.
        services.AddSingleton<SessionConnectionFilter>();
        services.AddHostedService(provider => provider.GetRequiredService<SessionConnectionFilter>());
        services.Configure<HubOptions>(options => options.AddFilter<SessionConnectionFilter>());
    }

    private static void addProtectionKeys(IServiceCollection services, IConfiguration configuration, string applicationName)
    {
        // Without a name, ASP.NET Core takes the folder, which can differ from server to server.
        var protection = services.AddDataProtection().SetApplicationName(applicationName);
        services.AddSingleton<ProtectionKeyRepository>();
        // Keys that the application stores itself, with PersistKeysTo..., stay where they are.
        services.AddOptions<KeyManagementOptions>().PostConfigure<ProtectionKeyRepository>((options, repository) => options.XmlRepository ??= repository);
        if (KeyCertificate.Load(configuration) is { } certificate)
            protection.ProtectKeysWithCertificate(certificate);
    }

    private static async Task addAdministratorsRowAsync(IAccountsDbContext db, CancellationToken cancelToken)
    {
        if (await db.AccountStates.AnyAsync(s => s.Name == AccountState.Administrators, cancelToken))
            return;
        db.AccountStates.Add(new AccountState { Name = AccountState.Administrators, Changed = DateTime.UtcNow });
        try
        {
            await db.SaveChangesAsync(cancelToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // Another server was faster.
        }
    }
}
