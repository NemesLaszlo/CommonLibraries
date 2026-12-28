using System.Security.Claims;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>What is special about a provider. Everything else is OpenID Connect.</summary>
/// <param name="name">The name in addresses and in the database. It never changes.</param>
/// <param name="setting">The name of its settings, which is also the one that people know.</param>
/// <param name="settings">The settings, which were checked at the start.</param>
internal abstract class LoginProvider(string name, string setting, ProviderLoginSettings settings)
{
    public string Name => name;

    public string Label => setting;

    /// <summary>Where the settings are, for the log.</summary>
    public string Section => $"{LoginSettings.Section}:{nameof(LoginSettings.OAuthSettings)}:{setting}";

    public string AppId => settings.AppId!.Trim();

    public string AppSecret => settings.AppSecret!.Trim();

    /// <summary>Where the provider sends the browser back to. Administrators have registered it there, so it never changes.</summary>
    public PathString CallbackPath => $"/api/account/callback/{name}";

    /// <summary>The address below which the provider describes itself.</summary>
    public abstract string Authority { get; }

    /// <summary>Sets what differs from other providers.</summary>
    public virtual void Configure(OpenIdConnectOptions options)
    {
    }

    /// <summary>Reads who signed in, from a token that was checked before.</summary>
    /// <exception cref="ProviderLoginException">The token does not say who it is.</exception>
    public abstract ProviderUser UserOf(ClaimsPrincipal claims);

    protected static string NeededOf(ClaimsPrincipal claims, string type) => ValueOf(claims, type)
        ?? throw new ProviderLoginException(ProviderLoginError.Failed, $"the token has no '{type}', so nobody knows who this is");

    protected static string? ValueOf(ClaimsPrincipal claims, string type) =>
        claims.FindFirst(type)?.Value.Trim() is { Length: > 0 } value ? value : null;

    /// <summary>True only when the provider says so. Without a word, or with another one, it is false.</summary>
    protected static bool IsTrue(ClaimsPrincipal claims, string type) => bool.TryParse(ValueOf(claims, type), out var isTrue) && isTrue;

    /// <summary>What is before the <c>@</c>: as a user name, the whole address would be shown to everybody.</summary>
    protected static string? NameIn(string? email) => email?.Split('@') is [{ Length: > 0 } user, _] ? user : null;
}
