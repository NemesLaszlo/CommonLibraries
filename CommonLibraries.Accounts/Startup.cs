using System.Security.Claims;
using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Authorization.Handlers;
using CommonLibraries.Accounts.Controllers;
using CommonLibraries.Accounts.Jobs;
using CommonLibraries.Accounts.Middlewares;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Accounts.Services.Login.OAuth;
using CommonLibraries.Accounts.Services.Login.Windows;
using CommonLibraries.Accounts.Services.Mail;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.AspNetCore.HostedJobs.Infra;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CommonLibraries;

/// <summary>Registers and starts accounts and login.</summary>
public static class AccountsStartup
{
    /// <summary>
    /// Registers accounts and login, with the settings of the sections <c>LoginSettings</c> and <c>HttpSettings</c>, and
    /// endpoints below <c>/api/account</c>. Needs <c>AddBaseServices</c>, the filters of <c>AddMvcFilters</c>, which turn errors into responses,
    /// and the tables of <see cref="IAccountsDbContext"/> in the database.
    /// </summary>
    /// <typeparam name="TError">The application's error codes.</typeparam>
    /// <typeparam name="TDbContext">The registered context that stores the accounts.</typeparam>
    /// <typeparam name="TPermission">
    /// The application's permissions. The library needs <c>Public</c>, <c>UserReader</c>, <c>UserAdmin</c> and <c>SuperAdmin</c>; all others
    /// are the application's own. An endpoint names the one it needs: <c>[Authorize(nameof(Permission.UserReader))]</c>.
    /// </typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="configuration">The configuration of the application.</param>
    /// <param name="applicationName">
    /// The name of the application, the same on all its servers. The session cookie is named after it, and only an application of
    /// this name can read the cookie: another name signs everybody out.
    /// </param>
    /// <param name="mapError">Gives every <see cref="AccountError"/> a code of the application.</param>
    /// <param name="permissionTree">
    /// For each permission, those that it includes directly; an empty list when there are none. What these include follows by itself.
    /// <c>SuperAdmin</c> includes all others and has no line.
    /// </param>
    /// <param name="configure">Adds what not every application has: its own fields, emails, the logins of a company.</param>
    /// <exception cref="ArgumentException">The name cannot be used, or the permissions have a mistake, such as a circle.</exception>
    /// <exception cref="InvalidOperationException">An error has no code, or the certificate for the keys cannot be used.</exception>
    public static void AddAccounts<TError, TDbContext, TPermission>(this CommonServicesBuilder builder, IConfiguration configuration,
        string applicationName, Func<AccountError, TError> mapError, IReadOnlyDictionary<TPermission, TPermission[]> permissionTree,
        Action<AccountsBuilder>? configure = null)
        where TError : struct, Enum where TDbContext : class, IAccountsDbContext where TPermission : struct, Enum
    {
        var services = builder.Services;
        services.AddSingleton(new ApplicationName(applicationName));
        services.AddSingleton<IAccountErrors>(new AccountErrors<TError>(mapError));
        addPermissions(services, AppPermissions.Of(permissionTree));
        services.AddScoped<IAccountsDbContext>(provider => provider.GetRequiredService<TDbContext>());
        services.AddScoped<IAccountService, AccountService>();
        services.AddSingleton<AccountsStart>();
        services.AddHostedService(provider => provider.GetRequiredService<AccountsStart>());
        services.TryAddSingleton(TimeProvider.System);
        services.Configure<HttpSettings>(configuration.GetSection(HttpSettings.Section));
        services.AddSingleton<IValidateOptions<LoginSettings>, LoginSettingsValidator>();
        services.AddOptions<LoginSettings>().Bind(configuration.GetSection(LoginSettings.Section)).ValidateOnStart();
        services.Configure<LocalLoginSettings>(configuration.GetSection(LocalLoginSettings.Section));
        var accounts = new AccountsBuilder(services);
        services.AddControllers().ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new AccountControllerProvider(accounts)));
        addAccounts(services);
        services.AddDirectoryLogin();
        services.AddProviderLogins();
        services.AddWindowsLogin();
        addRequestChecks(services);
        addSessions(services);
        addProtectionKeys(services, configuration, applicationName);
        services.Configure<CleanUpSettings>(configuration.GetSection(CleanUpSettings.Section));
        builder.AddHostedJob<CleanUpJob, CleanUpSettings>();
        configure?.Invoke(accounts);
    }

    /// <summary>
    /// Prepares the tables and the keys that protect cookies, and starts the clean-up. Call it after the migration and before the
    /// first request. Several servers may do it at the same time.
    /// </summary>
    /// <exception cref="OptionsValidationException">
    /// Settings are missing or contradict each other, or the directory does not have what they name.
    /// </exception>
    /// <exception cref="InvalidOperationException">A key in the database cannot be read with the certificate of the settings.</exception>
    public static async Task InitializeAccountsAsync(this IServiceProvider services, CancellationToken cancelToken = default)
    {
        checkSettings(services);
        await services.GetRequiredService<DirectoryStartCheck>().RunAsync(cancelToken);
        await using (var scope = services.CreateAsyncScope())
            await addAdministratorsRowAsync(scope.ServiceProvider.GetRequiredService<IAccountsDbContext>(),
                services.GetRequiredService<TimeProvider>(), cancelToken);
        checkProtectionKeys(services.GetRequiredService<IKeyManager>(), services.GetRequiredService<TimeProvider>());
        // Makes the first key when there is none. If that fails, the start stops here and not at the first sign-in.
        services.GetRequiredService<IDataProtectionProvider>().CreateProtector(nameof(InitializeAccountsAsync)).Protect([]);
        // The tables are there, so this job does not have to wait for InitializeHostedJobs.
        services.GetRequiredService<HostedJobInitService>().Initialize<CleanUpJob>();
        services.GetRequiredService<AccountsStart>().IsInitialized = true;
    }

    /// <summary>
    /// Takes the addresses of the caller and of the site from the proxies in <c>HttpSettings:TrustedProxies</c>, and refuses what
    /// pages of other sites send with the user's cookie. Goes first in the pipeline, before <c>UseSecurityHeaders</c> and
    /// <c>UseRouting</c>, so everything after it sees the real addresses; only <c>UsePathBase</c> goes before it.
    /// </summary>
    /// <exception cref="OptionsValidationException">Settings are missing or contradict each other.</exception>
    public static void UseAccounts(this CommonInitBuilder builder)
    {
        var services = builder.Application.ApplicationServices;
        checkSettings(services);
        // IIS can name the Windows account of a caller as the user of the request. An endpoint that only wants somebody who is signed in would
        // let everybody in who has one, also without an account here. Only the session cookie says who is signed in.
        builder.Application.Use((context, next) =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity());
            return next(context);
        });
        services.GetRequiredService<ForwardedRequests>().Use(builder.Application);
        services.GetRequiredService<OriginCheck>().Use(builder.Application);
        services.GetRequiredService<AccountsStart>().IsUsed = true;
    }

    /// <summary>Reading the settings checks them. What uses <see cref="HttpSettings"/> relies on this.</summary>
    private static void checkSettings(IServiceProvider services) => _ = services.GetRequiredService<IOptions<LoginSettings>>().Value;

    private static void addAccounts(IServiceCollection services)
    {
        services.AddSingleton<IAttemptLimitService, AttemptLimitService>();
        services.AddSingleton<LoginRefusal>();
        services.AddScoped<IAccountEventService, AccountEventService>();
        services.AddScoped<IAccountCreationService, AccountCreationService>();
        services.AddScoped<IExternalAccountService, ExternalAccountService>();
        services.AddScoped<IExternalSignInService, ExternalSignInService>();
        services.AddSingleton<ReturnAddresses>();
        services.AddScoped<IGivenPermissionService, GivenPermissionService>();
        services.AddScoped<IAccountTokenService, AccountTokenService>();
        services.AddScoped<IAccountQueryService, AccountQueryService>();
        services.AddScoped<IAccountAdministrationService, AccountAdministrationService>();
        services.AddScoped<IAccountDeletionService, AccountDeletionService>();
        services.AddScoped<IAdministratorCommandService, AdministratorCommandService>();
        services.AddScoped<IAccountEmailService, AccountEmailService>();
        services.AddScoped<IOwnerCheckService, OwnerCheckService>();
        services.AddScoped<IPasswordCheckService, PasswordCheckService>();
        services.AddScoped<ILocalAccountService, LocalAccountService>();
        services.AddScoped<ILocalPasswordService, LocalPasswordService>();
        services.AddScoped<ISignedInUserService, SignedInUserService>();
        services.AddScoped<MailLinks>();
        services.AddScoped<IAccountMailService, AccountMailService>();
        services.AddSingleton<MailQueue>();
        services.AddHostedService(provider => provider.GetRequiredService<MailQueue>());
    }

    private static void addPermissions(IServiceCollection services, AppPermissions permissions)
    {
        services.AddSingleton(permissions);
        services.AddSingleton<HeldPermissions>();
        services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
        services.AddAuthorization(options =>
        {
            foreach (var permission in permissions.All)
                options.AddPolicy(permission, policy => policy.AddRequirements(new PermissionRequirement(permission)));
        });
    }

    private static void addRequestChecks(IServiceCollection services)
    {
        services.AddSingleton<PublicAddress>();
        services.AddSingleton<ForwardedRequests>();
        services.AddSingleton<ErrorResponses>();
        services.AddSingleton<OriginCheck>();
        services.AddSingleton<MatcherPolicy, SameOriginMatcherPolicy>();
        services.AddScoped<IAuthorizationHandler, CompleteProfileHandler>();
    }

    private static void addSessions(IServiceCollection services)
    {
        services.AddSingleton<SessionStore>();
        services.AddSingleton<SessionCookie>();
        services.AddScoped<ISessionService, SessionService>();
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
                options.Events.OnRedirectToAccessDenied = redirect => CompleteProfileHandler.Refused(redirect.HttpContext)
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

    /// <summary>
    /// ASP.NET Core would only log a key that it cannot read and take another one. Then servers with and without the right
    /// certificate would use different keys, and users would be signed in on some of them only.
    /// </summary>
    private static void checkProtectionKeys(IKeyManager keys, TimeProvider clock)
    {
        foreach (var key in keys.GetAllKeys().Where(k => !k.IsRevoked && k.ExpirationDate > clock.GetUtcNow()))
            try
            {
                key.CreateEncryptor();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"The key {key.KeyId}, which protects the session cookies, cannot be read. It was " +
                    "encrypted with another certificate than that of LoginSettings:KeyCertificate. Put the old certificate back. Or delete " +
                    "the rows of the table AccountProtectionKeys: then the application makes a new key, and everybody has to sign in again.", ex);
            }
    }

    private static async Task addAdministratorsRowAsync(IAccountsDbContext db, TimeProvider clock, CancellationToken cancelToken)
    {
        if (await db.AccountStates.AnyAsync(s => s.Name == AccountState.Administrators, cancelToken))
            return;
        db.AccountStates.Add(new AccountState { Name = AccountState.Administrators, Changed = clock.GetUtcNow().UtcDateTime });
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
