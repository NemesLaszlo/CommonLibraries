using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Login.Windows;

/// <summary>
/// Takes the place of IIS with Windows Authentication: it believes the header <c>X-Windows-Account</c>. That has the kind of the account, its
/// name and, when there is one, its security identifier, with spaces in between.
/// </summary>
internal sealed class StandInWindowsServer(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory log, UrlEncoder url)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, log, url)
{
    public const string Header = "X-Windows-Account";

    private const string SchemeName = "Windows";

    /// <summary>Registers it.</summary>
    /// <param name="services">The services of the application.</param>
    /// <param name="isEnabled">Whether Windows Authentication is on in the server.</param>
    public static void AddTo(IServiceCollection services, bool isEnabled)
    {
        services.AddSingleton<IServerIntegratedAuth>(new Announcement(isEnabled));
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, StandInWindowsServer>(SchemeName, null);
        services.AddSingleton<IStartupFilter, UserOfRequest>();
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(
        userOf(Request.Headers[Header].ToString()) is { } user ? AuthenticateResult.Success(new AuthenticationTicket(user, SchemeName)) : AuthenticateResult.NoResult());

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = 401;
        Response.Headers.WWWAuthenticate = "Negotiate";
        return Task.CompletedTask;
    }

    private static ClaimsPrincipal? userOf(string header)
    {
        if (header.Split(' ') is not [var kind, var name, .. var sid])
            return null;
        Claim[] claims = [new(ClaimTypes.Name, name), .. sid.Select(s => new Claim(ClaimTypes.PrimarySid, s))];
        return new ClaimsPrincipal(new ClaimsIdentity(claims, kind));
    }

    private sealed record Announcement(bool IsEnabled) : IServerIntegratedAuth
    {
        public string AuthenticationScheme => SchemeName;
    }

    /// <summary>IIS makes the Windows account the user of the request, before the application sees it.</summary>
    private sealed class UserOfRequest : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, pipeline) =>
            {
                context.User = userOf(context.Request.Headers[Header].ToString()) ?? context.User;
                return pipeline(context);
            });
            next(app);
        };
    }
}
