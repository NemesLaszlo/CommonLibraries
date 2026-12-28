using System.Text;
using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Services.Mail;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// Stops the start when settings are missing or contradict each other, those of <see cref="HttpSettings"/> included. Each problem
/// is a sentence that names the setting; the value of a secret is never in it.
/// </summary>
internal sealed class LoginSettingsValidator(AppPermissions permissions, IOptions<HttpSettings> http, IConfiguration configuration,
    IServiceScopeFactory scopes, IEnumerable<IServerIntegratedAuth> servers, CompanyLogins? companyLogins = null) : IValidateOptions<LoginSettings>
{
    public ValidateOptionsResult Validate(string? name, LoginSettings options)
    {
        using var scope = scopes.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<MailLinks>();
        string[] problems =
        [
            .. problemsOfPlatform(),
            .. problemsOfMethods(options, links.CanSend),
            .. companyLogins == null ? problemsOfSupport(options) : [.. problemsOfDirectory(options), .. problemsOfWindows(options)],
            .. problemsOfProviders(options.OAuthSettings),
            .. problemsOfPublicUrl(options, links),
            .. problemsOfProxies(),
            .. problemsOfSessions(options),
            .. problemsOfLimits(options.Limits)
        ];
        return problems.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problems);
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
        if (!settings.EnabledMethods.Any())
            yield return "Nobody could sign in: switch a login method on, for example with LoginSettings:Local:Enabled.";
        if (settings.Local is { Enabled: true, RequireConfirmedEmail: true } && !canSend)
            yield return "LoginSettings:Local:RequireConfirmedEmail needs emails, and the application cannot send any now. Set its " +
                "mail server, or set LoginSettings:Local:RequireConfirmedEmail to false.";
    }

    private static IEnumerable<string> problemsOfSupport(LoginSettings settings)
    {
        var logins = new[] { ("Directory", settings.Directory.Enabled), ("Windows", settings.Windows.Enabled), ("OAuthSettings:Okta", settings.OAuthSettings.Okta.Enabled) };
        foreach (var (login, _) in logins.Where(l => l.Item2))
            yield return $"This application does not support LoginSettings:{login}. Set LoginSettings:{login}:Enabled to false.";
    }

    private IEnumerable<string> problemsOfDirectory(LoginSettings settings)
    {
        var directory = settings.Directory;
        // Windows login finds its users there too.
        if (!directory.Enabled && !settings.Windows.Enabled)
            yield break;
        foreach (var missing in missingOf("LoginSettings:Directory", (nameof(directory.Host), directory.Host),
            (nameof(directory.LdapRoot), directory.LdapRoot), (nameof(directory.User), directory.User),
            (nameof(directory.Password), directory.Password)))
            yield return missing;
        if (!settings.Local.Enabled && !settings.OAuthSettings.EnabledProviders.Any() && !directory.FilledAdminUsers.Any()
            && !directory.GroupsOf(AppPermissions.SuperAdmin).Any())
            yield return "Nobody could become an administrator, because all users come from the directory: name some in " +
                $"LoginSettings:Directory:AdminUsers, or a group in LoginSettings:Directory:PermissionGroups:{AppPermissions.SuperAdmin}.";
        if (directory.Port is < 1 or > 65535)
            yield return "LoginSettings:Directory:Port has to be between 1 and 65535.";
        if (!string.IsNullOrEmpty(directory.CaCertificatesPath) && !Path.Exists(directory.CaCertificatesPath))
            yield return $"LoginSettings:Directory:CaCertificatesPath names a file or folder that does not exist: {directory.CaCertificatesPath}.";
        if (directory.Timeout <= TimeSpan.Zero)
            yield return "LoginSettings:Directory:Timeout has to be longer than zero.";
        if (directory.Names.UserFilter?.Trim() is { Length: > 0 } filter && !(filter.StartsWith('(') && filter.EndsWith(')')))
            yield return "LoginSettings:Directory:Names:UserFilter has to be a filter in parentheses, such as (objectClass=person).";
        var others = permissions.All.Where(p => p != AppPermissions.Public).ToArray();
        foreach (var name in directory.PermissionGroups.Keys.Except(others, StringComparer.OrdinalIgnoreCase))
            yield return permissions.Find(name) == AppPermissions.Public
                ? $"LoginSettings:Directory:PermissionGroups names {AppPermissions.Public}, which everybody who is signed in has. Remove it."
                : $"LoginSettings:Directory:PermissionGroups names the permission '{name}', which the application does not have. " +
                    $"It has {string.Join(", ", others)}.";
        if (directory.RecheckInterval <= TimeSpan.Zero)
            yield return "LoginSettings:Directory:RecheckInterval has to be longer than zero.";
        if (directory.OfflineLimit < directory.RecheckInterval)
            yield return "LoginSettings:Directory:OfflineLimit cannot be shorter than LoginSettings:Directory:RecheckInterval.";
    }

    private IEnumerable<string> problemsOfWindows(LoginSettings settings)
    {
        if (!settings.Windows.Enabled)
            yield break;
        if (string.IsNullOrWhiteSpace(settings.Windows.Domain))
            yield return "LoginSettings:Windows:Domain is missing.";
        if (settings.Directory.Type != DirectoryType.ActiveDirectory)
            yield return "LoginSettings:Windows needs LoginSettings:Directory:Type to be ActiveDirectory.";
        else if (settings.Windows.Domain?.Trim() is { Length: > 0 } domain && settings.Directory.LdapRoot is { Length: > 0 } root
            && !DomainName.IsIn(domain, DomainName.Of(root)))
            yield return $"LoginSettings:Windows:Domain is '{domain}', but LoginSettings:Directory:LdapRoot is in the domain " +
                $"'{DomainName.Of(root)}'. Nobody could sign in with a Windows account.";
        // Only IIS and HTTP.sys have one, and they want to do the work themselves.
        if (servers.LastOrDefault() is { IsEnabled: false })
            yield return "LoginSettings:Windows needs Windows Authentication in IIS, and there it is switched off. Set both Windows " +
                "Authentication and Anonymous Authentication to Enabled for this application: the second one is for all other pages.";
        if (http.Value.TrustedProxies is { Length: > 0 } && !settings.Windows.ProxyKeepsConnections)
            yield return "LoginSettings:Windows does not work behind the proxies of HttpSettings:TrustedProxies, because one user could get the " +
                "login of another. When each user has a connection of their own to the application, set LoginSettings:Windows:ProxyKeepsConnections.";
    }

    private static IEnumerable<string> problemsOfProviders(OAuthLoginSettings settings)
    {
        foreach (var (_, setting, provider) in settings.EnabledProviders)
            foreach (var missing in missingOf($"LoginSettings:OAuthSettings:{setting}", (nameof(provider.AppId), provider.AppId),
                (nameof(provider.AppSecret), provider.AppSecret)))
                yield return missing;
        if (settings.Microsoft.Enabled && string.IsNullOrWhiteSpace(settings.Microsoft.TenantId))
            yield return "LoginSettings:OAuthSettings:Microsoft:TenantId is missing.";
        if (settings.Okta.Enabled && !isHttps(settings.Okta.OktaDomain))
            yield return "LoginSettings:OAuthSettings:Okta:OktaDomain has to be an address like https://example.okta.com.";
        if (settings.Okta.Enabled && !string.IsNullOrWhiteSpace(settings.Okta.IssuerUrl) && !isHttps(settings.Okta.IssuerUrl))
            yield return "LoginSettings:OAuthSettings:Okta:IssuerUrl has to be an address like https://example.okta.com/oauth2/default, or empty.";
        if (settings.SessionDuration <= TimeSpan.Zero)
            yield return "LoginSettings:OAuthSettings:SessionDuration has to be longer than zero.";
    }

    private IEnumerable<string> problemsOfPublicUrl(LoginSettings settings, MailLinks links)
    {
        if (links.CanSend && !links.HasAddress)
            yield return "HttpSettings:PublicUrl is missing. The links in emails need it.";
        var address = http.Value.PublicUrl;
        if (string.IsNullOrWhiteSpace(address))
            yield break;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
            || url.Query.Length > 0 || url.Fragment.Length > 0 || url.UserInfo.Length > 0)
            yield return "HttpSettings:PublicUrl has to be an address like https://app.example.com.";
        else if (url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback && settings.OAuthSettings.EnabledProviders.Any())
            yield return "HttpSettings:PublicUrl has to start with https://, because a login method of LoginSettings:OAuthSettings is on.";
    }

    private IEnumerable<string> problemsOfProxies()
    {
        foreach (var proxy in (http.Value.TrustedProxies ?? []).Where(p => !TrustedProxies.TryParse(p, out _, out _)))
            yield return $"HttpSettings:TrustedProxies has an entry that is neither an address nor a range: '{proxy}'.";
        // This switch of ASP.NET Core believes the headers of everybody, before the library sees the request.
        if (string.Equals(configuration["ForwardedHeaders_Enabled"], "true", StringComparison.OrdinalIgnoreCase))
            yield return "ASPNETCORE_FORWARDEDHEADERS_ENABLED accepts forwarded headers from everybody. Remove it, and name the proxies in " +
                "HttpSettings:TrustedProxies.";
    }

    private static IEnumerable<string> problemsOfSessions(LoginSettings settings)
    {
        if (settings.SessionDuration <= TimeSpan.Zero)
            yield return "LoginSettings:SessionDuration has to be longer than zero.";
        if (settings.SessionCheckInterval < TimeSpan.FromSeconds(1) || settings.SessionCheckInterval > TimeSpan.FromDays(1))
            yield return "LoginSettings:SessionCheckInterval has to be at least a second and at most a day.";
        if (!string.IsNullOrEmpty(settings.KeyCertificate.Path) && !File.Exists(settings.KeyCertificate.Path))
            yield return $"LoginSettings:KeyCertificate:Path names a file that does not exist: {settings.KeyCertificate.Path}.";
    }

    private static IEnumerable<string> problemsOfLimits(LimitSettings limits)
    {
        if (limits.Window <= TimeSpan.Zero)
            yield return "LoginSettings:Limits:Window has to be longer than zero.";
        var counts = new (string Name, int Value)[]
        {
            (nameof(limits.LocalMaxFailures), limits.LocalMaxFailures),
            (nameof(limits.DirectoryMaxFailures), limits.DirectoryMaxFailures),
            (nameof(limits.DirectoryMaxFailuresFromAllClients), limits.DirectoryMaxFailuresFromAllClients),
            (nameof(limits.MaxFailuresPerClient), limits.MaxFailuresPerClient),
            (nameof(limits.MaxRequestsPerClient), limits.MaxRequestsPerClient)
        };
        foreach (var (name, _) in counts.Where(c => c.Value < 1))
            yield return $"LoginSettings:Limits:{name} has to be at least 1.";
    }

    private static bool isHttps(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps;

    private static IEnumerable<string> missingOf(string section, params (string Name, string? Value)[] settings) =>
        settings.Where(s => string.IsNullOrWhiteSpace(s.Value)).Select(s => $"{section}:{s.Name} is missing.");
}
