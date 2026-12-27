using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>
/// Registers each provider that is switched on with ASP.NET Core, and tells its handler what to do. Nothing here asks the provider: that
/// happens when the first person wants to sign in there, so a provider that does not answer stops no start.
/// </summary>
internal sealed class ProviderSchemes(LoginProviders providers, PublicAddress address, TimeProvider clock)
    : IConfigureOptions<AuthenticationOptions>, IConfigureNamedOptions<OpenIdConnectOptions>
{
    /// <summary>How long somebody can take at the provider.</summary>
    public static readonly TimeSpan MostTimeAtProvider = TimeSpan.FromMinutes(15);

    /// <summary>How long the application waits for an answer of the provider, while a person looks at an empty page.</summary>
    public static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(10);

    public void Configure(AuthenticationOptions options)
    {
        foreach (var provider in providers.Enabled)
            options.AddScheme<ProviderHandler>(provider.Name, provider.Label);
    }

    public void Configure(OpenIdConnectOptions options) => Configure(Options.DefaultName, options);

    public void Configure(string? name, OpenIdConnectOptions options)
    {
        // The application can have schemes of its own.
        if (providers.Find(name) is not { } provider)
            return;
        options.Authority = provider.Authority;
        options.ClientId = provider.AppId;
        options.ClientSecret = provider.AppSecret;
        options.CallbackPath = provider.CallbackPath;
        // The code flow: no token goes through the browser. With "query" the way back is a plain link, so the cookies of the login need
        // not be open to requests from other sites.
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query;
        options.UsePkce = true;
        options.SaveTokens = false;
        options.DisableTelemetry = true;
        options.Scope.Clear();
        foreach (var scope in new[] { "openid", "profile", "email" })
            options.Scope.Add(scope);
        // What the token says stays under the names that the provider gave it, with the issuer, which the handler would throw away.
        options.MapInboundClaims = false;
        options.ClaimActions.Remove("iss");
        // Signing out ends the session here, not the one at the provider. An empty path means that the handler answers nobody.
        options.RemoteSignOutPath = PathString.Empty;
        options.SignedOutCallbackPath = PathString.Empty;
        options.TimeProvider = clock;
        options.BackchannelTimeout = AnswerTimeout;
        options.RemoteAuthenticationTimeout = MostTimeAtProvider;
        options.ProtocolValidator.NonceLifetime = MostTimeAtProvider;
        options.CorrelationCookie = new CallbackCookie(address, provider.CallbackPath, "provider-login.", MostTimeAtProvider);
        options.NonceCookie = new CallbackCookie(address, provider.CallbackPath, "provider-nonce.", MostTimeAtProvider);
        options.EventsType = typeof(ProviderEvents);
        provider.Configure(options);
    }
}
