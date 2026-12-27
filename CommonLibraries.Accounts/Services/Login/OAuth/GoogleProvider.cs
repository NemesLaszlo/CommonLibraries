using System.Security.Claims;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>Accounts of Google, private ones and those of a Google Workspace.</summary>
internal sealed class GoogleProvider(string name, string setting, ProviderLoginSettings settings) : LoginProvider(name, setting, settings)
{
    private const string Issuer = "https://accounts.google.com";

    public override string Authority => Issuer;

    // Google writes its name in two ways, and describes itself with the longer one only.
    public override void Configure(OpenIdConnectOptions options) => options.TokenValidationParameters.ValidIssuer = "accounts.google.com";

    public override ProviderUser UserOf(ClaimsPrincipal claims)
    {
        var email = ValueOf(claims, "email");
        // Always the longer name, or one person would be two.
        return new ProviderUser(Name, Issuer, NeededOf(claims, "sub"), NameIn(email), ValueOf(claims, "name"), email, isConfirmed(claims, email));
    }

    // Google vouches for its own addresses, and for those of an organization, whose tokens have "hd". Any other address was confirmed
    // when the account was made, and can belong to somebody else by now.
    private static bool isConfirmed(ClaimsPrincipal claims, string? email) => email != null && IsTrue(claims, "email_verified")
        && (email.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) || ValueOf(claims, "hd") != null);
}
