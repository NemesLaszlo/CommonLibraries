using System.Text.Encodings.Web;
using CommonLibraries.Accounts.Models.Login;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>
/// ASP.NET Core's own handler, which does the work, with two differences. It writes no log, because its lines have cookies, the state and
/// even tokens in them: <see cref="ProviderFailures"/> writes one line for each failure instead. And it answers at the endpoint only: on
/// its own it would answer before the application knows the real address of the caller and the session of the browser.
/// </summary>
internal sealed class ProviderHandler(IOptionsMonitor<OpenIdConnectOptions> options, HtmlEncoder html, UrlEncoder url)
    : OpenIdConnectHandler(options, NullLoggerFactory.Instance, html, url)
{
    private bool _isAtEndpoint;

    /// <summary>Answers a browser that comes back from the provider.</summary>
    public Task HandleCallbackAsync()
    {
        _isAtEndpoint = true;
        return HandleRequestAsync();
    }

    public override Task<bool> ShouldHandleRequestAsync() => Task.FromResult(_isAtEndpoint);

    /// <summary>The session cookie says who is signed in, never a provider.</summary>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());

    protected override bool ValidateCorrelationId(AuthenticationProperties properties) => base.ValidateCorrelationId(properties)
        ? true
        : throw new ProviderLoginException(ProviderLoginError.Expired, "the browser has no cookie from the start of this login. It was begun in " +
            "another browser, is finished already, or the browser keeps no cookies");
}
