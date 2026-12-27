using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

internal sealed class ProviderLoginService(LoginProviders providers, ReturnAddresses returns, ProviderFailures failures,
    IOptionsMonitor<OpenIdConnectOptions> options, TimeProvider clock) : IProviderLoginService
{
    public async Task<string> StartAsync(HttpContext context, string name, string? returnUrl, Guid? linkingSession = null)
    {
        var path = ReturnAddresses.PathOf(returnUrl);
        var isLinking = linkingSession != null;
        if (providers.Find(name) is not { } provider)
            return returns.OfError(context.Request, name, failures.LogNotEnabled(name), path, isLinking);
        var state = new AuthenticationProperties
        {
            RedirectUri = path,
            ExpiresUtc = clock.GetUtcNow() + ProviderSchemes.MostTimeAtProvider
        };
        if (isLinking)
            state.SetString(ProviderEvents.LinkingSession, linkingSession.ToString());
        try
        {
            await ProviderMetadata.LoadAsync(options.Get(name), context.RequestAborted);
            await context.ChallengeAsync(name, state);
            return takeRedirect(context.Response);
        }
        catch (Exception ex)
        {
            return returns.OfError(context.Request, name, failures.Log(context, provider, ex), path, isLinking);
        }
    }

    public async Task CompleteAsync(HttpContext context, string name)
    {
        if (providers.Find(name) == null)
        {
            context.Response.Redirect(returns.OfError(context.Request, name, failures.LogNotEnabled(name), ReturnAddresses.PathOf(null), isLinking: false));
            return;
        }
        var handlers = context.RequestServices.GetRequiredService<IAuthenticationHandlerProvider>();
        await ((ProviderHandler)(await handlers.GetHandlerAsync(context, name))!).HandleCallbackAsync();
    }

    // The handler can only redirect. A page that begins a link with a script needs the address instead.
    private static string takeRedirect(HttpResponse response)
    {
        var address = response.Headers.Location.ToString();
        response.Headers.Remove("Location");
        response.StatusCode = StatusCodes.Status200OK;
        return address;
    }
}
