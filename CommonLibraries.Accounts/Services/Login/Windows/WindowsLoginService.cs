using System.Security.Claims;
using System.Text.Encodings.Web;
using CommonLibraries.Accounts.Middlewares;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Windows;

internal sealed class WindowsLoginService(IOptions<LoginSettings> login, IAuthenticationHandlerProvider handlers, IDirectoryService directory,
    IDirectoryAccountService accounts, ReturnAddresses returns, WindowsFailures failures) : IWindowsLoginService
{
    /// <summary>The name in the address of the sign-in page, where providers have theirs.</summary>
    private const string Provider = "windows";

    private readonly WindowsLoginSettings _settings = login.Value.Windows;

    public async Task SignInAsync(HttpContext context, string? returnUrl)
    {
        var path = ReturnAddresses.PathOf(returnUrl);
        var error = refusalOf(context);
        if (error == null)
        {
            var handler = (WindowsHandler)(await handlers.GetHandlerAsync(context, WindowsSchemes.Name))!;
            if (await handler.ContinueAsync())
                return;
            // In IIS, this asks IIS.
            var answer = await context.AuthenticateAsync(WindowsSchemes.Name);
            if (!answer.Succeeded)
            {
                await askAsync(context, path);
                return;
            }
            error = await enterAsync(context, answer.Principal);
        }
        context.Response.Redirect(error is { } reason ? addressOf(context.Request, reason, path) : returns.Of(context.Request, path));
    }

    private ProviderLoginError? refusalOf(HttpContext context)
    {
        if (!_settings.Enabled)
            return failures.LogNotEnabled();
        // The start refuses the proxies of the settings. This finds others, when they say that they are there.
        return !_settings.ProxyKeepsConnections && (ForwardedRequests.IsForwarded(context.Request) || context.Request.Headers.ContainsKey("Via"))
            ? failures.LogProxy(context)
            : null;
    }

    private async Task<ProviderLoginError?> enterAsync(HttpContext context, ClaimsPrincipal principal)
    {
        var cancelToken = context.RequestAborted;
        try
        {
            var windows = WindowsAccount.Of(principal);
            var found = windows switch
            {
                null => new DirectoryResult(DirectoryAnswer.NotFound),
                { Sid: { } sid } => await directory.FindBySidAsync(sid, cancelToken),
                _ => await directory.FindByPrincipalAsync(windows.Name, cancelToken)
            };
            var error = found.IsFound ? (await accounts.BeginAsync(context, found.User, cancelToken)).Error : errorOf(found.Answer);
            if (error is { } notAccepted)
                failures.LogNotAccepted(windows, notAccepted);
            return error;
        }
        catch (Exception ex) when (!cancelToken.IsCancellationRequested)
        {
            return failures.LogOwn(ex);
        }
    }

    /// <summary>
    /// Asks the browser for the Windows account. It shows the page of this answer only when it has none to send, or when the person closes
    /// the window for the password. So the page leads back to the application.
    /// </summary>
    private async Task askAsync(HttpContext context, string path)
    {
        await context.ChallengeAsync(WindowsSchemes.Name);
        var address = HtmlEncoder.Default.Encode(addressOf(context.Request, ProviderLoginError.Canceled, path));
        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.WriteAsync($"""
            <!DOCTYPE html>
            <html lang="en">
            <head><title>Sign in</title><meta http-equiv="refresh" content="0; url={address}"></head>
            <body><a href="{address}">Back to the sign-in page</a></body>
            </html>
            """, context.RequestAborted);
    }

    private string addressOf(HttpRequest request, ProviderLoginError error, string path) =>
        returns.OfError(request, Provider, error, path, isLinking: false);

    private static ProviderLoginError errorOf(DirectoryAnswer answer) => answer switch
    {
        DirectoryAnswer.NoAnswer => ProviderLoginError.Unavailable,
        DirectoryAnswer.Disabled => ProviderLoginError.AccountDisabled,
        _ => ProviderLoginError.UnknownWindowsAccount
    };
}
