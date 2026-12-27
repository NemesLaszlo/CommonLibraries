using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// Stops the start when settings are missing or contradict each other. Each problem is a sentence that names the setting; the
/// value of a secret is never in it.
/// </summary>
internal sealed class LoginSettingsValidator(AccountsSetup setup, IConfiguration configuration, IHostEnvironment environment,
    IServiceScopeFactory scopes) : IValidateOptions<LoginSettings>
{
    public ValidateOptionsResult Validate(string? name, LoginSettings options)
    {
        var canSend = canSendMessages();
        string[] problems =
        [
            .. problemsOfPlatform(),
            .. problemsOfMethods(options, canSend),
            .. problemsOfDirectory(options),
            .. problemsOfWindows(options),
            .. problemsOfProviders(options.OAuth),
            .. problemsOfPublicUrl(options, canSend),
            .. problemsOfProxies(options),
            .. problemsOfSessions(options),
            .. problemsOfLimits(options.Limits)
        ];
        return problems.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problems);
    }

    private bool canSendMessages()
    {
        using var scope = scopes.CreateScope();
        return scope.ServiceProvider.GetService<IAccountMessages>()?.CanSend == true;
    }

    private static IEnumerable<string> problemsOfPlatform()
    {
        // The comparison form of names needs it, and .NET leaves it out without a word when it runs without ICU.
        if ("e\u0301".Normalize(NormalizationForm.FormC) != "\u00e9")
            yield return "Names cannot be compared, because .NET runs in the globalization-invariant mode. Install ICU and set " +
                "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT to false.";
    }

    private static IEnumerable<string> problemsOfMethods(LoginSettings settings, bool canSend)
    {
        if (!settings.Local.Enabled && !settings.Directory.Enabled && !settings.Windows.Enabled && !settings.OAuth.EnabledProviders.Any())
            yield return "Nobody could sign in: switch a login method on, for example with LoginSettings:Local:Enabled.";
        if (settings.Local is { Enabled: true, RequireConfirmedEmail: true } && !canSend)
            yield return "LoginSettings:Local:RequireConfirmedEmail needs emails, and the application cannot send any now.";
    }

    private IEnumerable<string> problemsOfDirectory(LoginSettings settings)
    {
        var directory = settings.Directory;
        // Windows login finds its users there too.
        if (!directory.Enabled && !settings.Windows.Enabled)
            yield break;
        foreach (var missing in missingOf("LoginSettings:Directory", (nameof(directory.Server), directory.Server),
            (nameof(directory.SearchBase), directory.SearchBase), (nameof(directory.UserName), directory.UserName),
            (nameof(directory.Password), directory.Password)))
            yield return missing;
        var administrators = setup.Roles[^1];
        if (!settings.Local.Enabled && !settings.OAuth.EnabledProviders.Any() && !hasEntry(directory.AdminUsers)
            && !hasEntry(directory.RoleGroups.GetValueOrDefault(administrators)))
            yield return "Nobody could become an administrator, because all users come from the directory: name some in " +
                $"LoginSettings:Directory:AdminUsers, or a group in LoginSettings:Directory:RoleGroups:{administrators}.";
        if (directory.Port is < 1 or > 65535)
            yield return "LoginSettings:Directory:Port has to be between 1 and 65535.";
        if (directory is { StartTls: true, AllowUnencrypted: true })
            yield return "LoginSettings:Directory:StartTls and LoginSettings:Directory:AllowUnencrypted contradict each other: set one of them.";
        if (!string.IsNullOrEmpty(directory.CaCertificatesPath) && !Path.Exists(directory.CaCertificatesPath))
            yield return $"LoginSettings:Directory:CaCertificatesPath names a file or folder that does not exist: {directory.CaCertificatesPath}.";
        if (directory.Timeout <= TimeSpan.Zero)
            yield return "LoginSettings:Directory:Timeout has to be longer than zero.";
        foreach (var role in directory.RoleGroups.Keys.Except(setup.Roles))
            yield return $"LoginSettings:Directory:RoleGroups names the role '{role}', which the application does not have. " +
                $"Its roles are {string.Join(", ", setup.Roles)}.";
        if (settings.DirectoryRecheckInterval <= TimeSpan.Zero)
            yield return "LoginSettings:DirectoryRecheckInterval has to be longer than zero.";
        if (settings.DirectoryOfflineLimit < settings.DirectoryRecheckInterval)
            yield return "LoginSettings:DirectoryOfflineLimit cannot be shorter than LoginSettings:DirectoryRecheckInterval.";
    }

    private static IEnumerable<string> problemsOfWindows(LoginSettings settings)
    {
        if (!settings.Windows.Enabled)
            yield break;
        if (string.IsNullOrWhiteSpace(settings.Windows.Domain))
            yield return "LoginSettings:Windows:Domain is missing.";
        if (settings.Directory.Type != DirectoryType.ActiveDirectory)
            yield return "LoginSettings:Windows needs LoginSettings:Directory:Type to be ActiveDirectory.";
        if (settings.TrustedProxies is { Length: > 0 } && !settings.Windows.ProxyKeepsConnections)
            yield return "LoginSettings:Windows does not work behind the proxies of LoginSettings:TrustedProxies, because one user could get the " +
                "login of another. When each user has a connection of their own to the application, set LoginSettings:Windows:ProxyKeepsConnections.";
    }

    private static IEnumerable<string> problemsOfProviders(OAuthLoginSettings settings)
    {
        foreach (var (_, setting, provider) in settings.EnabledProviders)
            foreach (var missing in missingOf($"LoginSettings:OAuth:{setting}", (nameof(provider.ClientId), provider.ClientId),
                (nameof(provider.ClientSecret), provider.ClientSecret)))
                yield return missing;
        if (settings.Microsoft.Enabled && string.IsNullOrWhiteSpace(settings.Microsoft.TenantId))
            yield return "LoginSettings:OAuth:Microsoft:TenantId is missing.";
        if (settings.Okta.Enabled && !(Uri.TryCreate(settings.Okta.Issuer, UriKind.Absolute, out var issuer) && issuer.Scheme == Uri.UriSchemeHttps))
            yield return "LoginSettings:OAuth:Okta:Issuer has to be an address that starts with https://.";
        if (settings.SessionDuration <= TimeSpan.Zero)
            yield return "LoginSettings:OAuth:SessionDuration has to be longer than zero.";
    }

    private IEnumerable<string> problemsOfPublicUrl(LoginSettings settings, bool canSend)
    {
        if (canSend && !AccountMail.HasAddress(settings, environment))
            yield return "LoginSettings:PublicUrl is missing. The links in emails need it.";
        if (string.IsNullOrWhiteSpace(settings.PublicUrl))
            yield break;
        if (!Uri.TryCreate(settings.PublicUrl, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
            || url.Query.Length > 0 || url.Fragment.Length > 0 || url.UserInfo.Length > 0)
            yield return "LoginSettings:PublicUrl has to be an address like https://app.example.com.";
        else if (url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback && settings.OAuth.EnabledProviders.Any())
            yield return "LoginSettings:PublicUrl has to start with https://, because a login method of LoginSettings:OAuth is on.";
    }

    private IEnumerable<string> problemsOfProxies(LoginSettings settings)
    {
        foreach (var proxy in (settings.TrustedProxies ?? []).Where(p => !TrustedProxies.TryParse(p, out _, out _)))
            yield return $"LoginSettings:TrustedProxies has an entry that is neither an address nor a range: '{proxy}'.";
        // This switch of ASP.NET Core believes the headers of everybody, before the library sees the request.
        if (string.Equals(configuration["ForwardedHeaders_Enabled"], "true", StringComparison.OrdinalIgnoreCase))
            yield return "ASPNETCORE_FORWARDEDHEADERS_ENABLED accepts forwarded headers from everybody. Remove it, and name the proxies in " +
                "LoginSettings:TrustedProxies.";
        foreach (var path in (settings.HubPaths ?? []).Where(p => p is not ['/', _, ..]))
            yield return $"LoginSettings:HubPaths has an entry that is not a path like /hubs: '{path}'.";
    }

    private static IEnumerable<string> problemsOfSessions(LoginSettings settings)
    {
        if (settings.SessionDuration <= TimeSpan.Zero)
            yield return "LoginSettings:SessionDuration has to be longer than zero.";
        if (settings.SessionCheckInterval <= TimeSpan.Zero)
            yield return "LoginSettings:SessionCheckInterval has to be longer than zero.";
        if (settings.Cookie.Name is not { Length: > 0 } name || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            || name.StartsWith("__", StringComparison.Ordinal))
            yield return "LoginSettings:Cookie:Name can have letters, digits, '-', '_' and '.', and does not start with '__'.";
        if (!string.IsNullOrEmpty(settings.KeyCertificate.Path) && !File.Exists(settings.KeyCertificate.Path))
            yield return $"LoginSettings:KeyCertificate:Path names a file that does not exist: {settings.KeyCertificate.Path}.";
    }

    private static IEnumerable<string> problemsOfLimits(LimitSettings limits)
    {
        if (limits.Window <= TimeSpan.Zero)
            yield return "LoginSettings:Limits:Window has to be longer than zero.";
        var counts = new (string Name, int Value)[]
        {
            (nameof(limits.MaxFailures), limits.MaxFailures),
            (nameof(limits.DirectoryMaxFailures), limits.DirectoryMaxFailures),
            (nameof(limits.DirectoryMaxFailuresPerName), limits.DirectoryMaxFailuresPerName),
            (nameof(limits.MaxFailuresPerClient), limits.MaxFailuresPerClient),
            (nameof(limits.MaxRequestsPerClient), limits.MaxRequestsPerClient)
        };
        foreach (var (name, _) in counts.Where(c => c.Value < 1))
            yield return $"LoginSettings:Limits:{name} has to be at least 1.";
    }

    private static bool hasEntry(string[]? names) => names?.Any(n => !string.IsNullOrWhiteSpace(n)) == true;

    private static IEnumerable<string> missingOf(string section, params (string Name, string? Value)[] settings) =>
        settings.Where(s => string.IsNullOrWhiteSpace(s.Value)).Select(s => $"{section}:{s.Name} is missing.");
}
