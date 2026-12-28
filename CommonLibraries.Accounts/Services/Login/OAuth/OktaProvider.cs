using System.Security.Claims;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>The accounts of an organization at Okta.</summary>
internal sealed class OktaProvider(string name, string setting, OktaLoginSettings settings) : LoginProvider(name, setting, settings)
{
    public override string Authority => (string.IsNullOrWhiteSpace(settings.IssuerUrl) ? settings.OktaDomain! : settings.IssuerUrl).Trim().TrimEnd('/');

    public override void Configure(OpenIdConnectOptions options)
    {
        // Okta leaves things out of the token when there is another way to get them. This is the other way.
        options.GetClaimsFromUserInfoEndpoint = true;
        foreach (var claim in new[] { "email_verified", "preferred_username" })
            options.ClaimActions.MapUniqueJsonKey(claim, claim);
    }

    public override ProviderUser UserOf(ClaimsPrincipal claims)
    {
        var email = ValueOf(claims, "email");
        var login = ValueOf(claims, "preferred_username") ?? email;
        return new ProviderUser(Name, NeededOf(claims, "iss"), NeededOf(claims, "sub"), login?.Contains('@') == true ? NameIn(login) : login,
            ValueOf(claims, "name"), email, email != null && IsTrue(claims, "email_verified"));
    }
}
