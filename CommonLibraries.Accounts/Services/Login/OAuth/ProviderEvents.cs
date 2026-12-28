using CommonLibraries.Accounts.Models.Login;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>What happens at the steps of ASP.NET Core's handler. At the end, the browser goes to a page of the application.</summary>
internal sealed class ProviderEvents(LoginProviders providers, PublicAddress address, ReturnAddresses returns, ProviderFailures failures,
    TimeProvider clock) : OpenIdConnectEvents
{
    /// <summary>The name under which the state holds the session that links a login.</summary>
    public const string LinkingSession = "linking-session";

    /// <summary>On the way to the provider: the address to come back to is the public one.</summary>
    public override Task RedirectToIdentityProvider(RedirectContext context)
    {
        context.ProtocolMessage.RedirectUri = address.Of(context.Request) + context.Options.CallbackPath;
        return Task.CompletedTask;
    }

    /// <summary>On the way back, before anything else.</summary>
    public override async Task MessageReceived(MessageReceivedContext context)
    {
        // The handler has decrypted the state. It leaves out what is not from this application, and does not look how old it is.
        if (context.Properties?.ExpiresUtc is not { } end || end <= clock.GetUtcNow())
            context.Fail(new ProviderLoginException(ProviderLoginError.Expired, "the state of the login is missing, too old, or not from this application"));
        else if (string.IsNullOrEmpty(context.ProtocolMessage.Error))
            try
            {
                await ProviderMetadata.LoadAsync(context.Options, context.HttpContext.RequestAborted);
            }
            catch (Exception ex)
            {
                context.Fail(ex);
            }
    }

    /// <summary>Somebody has signed in at the provider, and the token has passed every check.</summary>
    public override async Task TicketReceived(TicketReceivedContext context)
    {
        var provider = providers.Find(context.Scheme.Name)!;
        var session = sessionIn(context.Properties);
        var path = ReturnAddresses.PathOf(context.ReturnUri);
        ProviderLoginError? error;
        try
        {
            var user = provider.UserOf(context.Principal!);
            var accounts = context.HttpContext.RequestServices.GetRequiredService<IProviderAccountService>();
            error = session is { } id ? await accounts.LinkAsync(context.HttpContext, user, id) : await accounts.SignInAsync(context.HttpContext, user);
            if (error is { } notAccepted)
                failures.LogNotAccepted(provider, notAccepted);
        }
        catch (Exception ex)
        {
            error = failures.LogOwn(context.HttpContext, provider, ex);
        }
        context.Response.Redirect(error is { } reason
            ? returns.OfError(context.Request, provider.Name, reason, path, session != null)
            : returns.Of(context.Request, path));
        context.HandleResponse();
    }

    /// <summary>Everything that goes wrong before that, from a canceled login to a token that is not valid.</summary>
    public override Task RemoteFailure(RemoteFailureContext context)
    {
        var provider = providers.Find(context.Scheme.Name)!;
        var error = failures.Log(context.HttpContext, provider, context.Failure!);
        context.Response.Redirect(returns.OfError(context.Request, provider.Name, error, ReturnAddresses.PathOf(context.Properties?.RedirectUri),
            sessionIn(context.Properties) != null));
        context.HandleResponse();
        return Task.CompletedTask;
    }

    private static Guid? sessionIn(AuthenticationProperties? state) =>
        Guid.TryParse(state?.GetString(LinkingSession), out var session) ? session : null;
}
