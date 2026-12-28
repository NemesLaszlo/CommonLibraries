using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Windows;

/// <summary>
/// Registers the login with a Windows account with ASP.NET Core when it is switched on. It is never the default: only the session cookie
/// says who is signed in.
/// </summary>
internal sealed class WindowsSchemes(IOptions<LoginSettings> login, WindowsFailures failures)
    : IConfigureOptions<AuthenticationOptions>, IConfigureNamedOptions<NegotiateOptions>
{
    public const string Name = "windows-login";

    public void Configure(AuthenticationOptions options)
    {
        if (login.Value.Windows.Enabled)
            options.AddScheme<WindowsHandler>(Name, displayName: null);
    }

    public void Configure(NegotiateOptions options) => Configure(Options.DefaultName, options);

    public void Configure(string? name, NegotiateOptions options)
    {
        // The application can have a scheme of its own.
        if (name != Name)
            return;
        // Whoever comes next over the same connection can be somebody else.
        options.PersistKerberosCredentials = false;
        options.PersistNtlmCredentials = false;
        options.Events = new NegotiateEvents
        {
            OnAuthenticationFailed = context =>
            {
                failures.LogHandshake(context.Exception);
                // The browser is asked again, as after a wrong password. When it gives up, it shows the way back.
                context.SkipHandler();
                return Task.CompletedTask;
            }
        };
    }
}
