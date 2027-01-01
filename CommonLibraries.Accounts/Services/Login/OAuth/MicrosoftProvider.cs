using System.Security.Claims;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>Accounts of Microsoft Entra ID, and private ones.</summary>
internal sealed class MicrosoftProvider(string name, string setting, MicrosoftLoginSettings settings)
    : LoginProvider(name, setting, settings)
{
    // The tenant that all private accounts are in, the same for everybody.
    private const string PrivateAccounts = "9188040d-6c67-4c5b-b112-36a304b66dad";
    private const string Tenant = "tid";
    private const string Person = "oid";

    private readonly string _tenant = settings.TenantId!.Trim();

    public override string Authority => $"https://login.microsoftonline.com/{_tenant}/v2.0";

    public override void Configure(OpenIdConnectOptions options)
    {
        // Many people have an account of their own and one of their company. Otherwise Microsoft takes the one that is signed in and does not ask.
        options.Prompt = OpenIdConnectPrompt.SelectAccount;
        options.TokenValidationParameters.IssuerValidatorUsingConfiguration = (issuer, token, _, configuration) =>
            checkIssuer(issuer, token as JsonWebToken, configuration as OpenIdConnectConfiguration);
    }

    /// <summary>
    /// The person is known by <c>tid</c> and <c>oid</c>. The usual <c>sub</c> differs from application to application, so a new
    /// registration at Microsoft would make strangers of everybody.
    /// </summary>
    public override ProviderUser UserOf(ClaimsPrincipal claims)
    {
        var email = ValueOf(claims, "email");
        // The login name can be a phone number, which is no user name to show.
        return new ProviderUser(Name, idOf(claims, Tenant), idOf(claims, Person), NameIn(ValueOf(claims, "preferred_username")) ?? NameIn(email),
            ValueOf(claims, "name"), email,
            // Microsoft says that it "isn't guaranteed to be correct and is mutable over time".
            IsEmailConfirmed: false);
    }

    /// <summary>
    /// Every tenant has an issuer of its own, so with <c>organizations</c> and <c>common</c> the description of Microsoft has a gap for
    /// it. The issuer of the token has to be that of the tenant in the token.
    /// </summary>
    private string checkIssuer(string issuer, JsonWebToken? token, OpenIdConnectConfiguration? microsoft)
    {
        if (token == null || microsoft?.Issuer == null || !token.TryGetPayloadValue<string>(Tenant, out var tenant) || !Guid.TryParse(tenant, out _))
            throw refused("the token has no tenant");
        if (issuer != microsoft.Issuer.Replace("{tenantid}", tenant, StringComparison.Ordinal) || !issuer.Contains(tenant, StringComparison.Ordinal))
            throw refused("the token is from another tenant than TenantId asks for, or than the token itself says");
        if (tenant == PrivateAccounts && _tenant.Equals("organizations", StringComparison.OrdinalIgnoreCase))
            throw refused("the token is for a private account, and TenantId asks for the accounts of organizations");
        return issuer;
    }

    // Always written the same way, because it is compared as text later.
    private static string idOf(ClaimsPrincipal claims, string type) => Guid.TryParse(NeededOf(claims, type), out var id)
        ? id.ToString()
        : throw refused($"the '{type}' in the token is not an id");

    private static ProviderLoginException refused(string reason) => new(ProviderLoginError.Failed, reason);
}
