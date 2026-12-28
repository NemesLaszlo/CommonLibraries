using CommonLibraries.Accounts.Middlewares;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.AspNetCore.Filters;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Services.Login.Windows;

/// <summary>Writes to the log why somebody could not sign in with a Windows account.</summary>
internal sealed class WindowsFailures(ILogger<WindowsFailures> log)
{
    private readonly FirstTimes _warned = new();

    /// <summary>Logs that somebody asked for this login while it is off.</summary>
    public ProviderLoginError LogNotEnabled()
    {
        log.LogInformation("Somebody asked for a login with a Windows account, but LoginSettings:Windows:Enabled is false");
        return ProviderLoginError.NotEnabled;
    }

    /// <summary>Logs that a request came through a proxy. Anybody can send such a header, so each address is told once.</summary>
    public ProviderLoginError LogProxy(HttpContext context)
    {
        var sender = context.Connection.RemoteIpAddress?.ToString() ?? "an unknown address";
        if (_warned.IsFirst(sender))
            log.LogWarning("Nobody can sign in with a Windows account through the proxy at {Sender}. If it shares its connections, one user " +
                "could get the login of another. Let the browsers reach the application without a proxy. Or, when the proxy gives each " +
                "user a connection of their own, set LoginSettings:Windows:ProxyKeepsConnections to true", sender);
        return ProviderLoginError.Failed;
    }

    /// <summary>Logs that Windows or Kerberos did not accept what a browser sent.</summary>
    public void LogHandshake(Exception failure)
    {
        // The message is a code then. Everything else is a problem of this server, for example a library that is missing.
        if (failure is AuthenticationFailureException)
            log.LogInformation("A Windows account was not accepted: {Reason}. That can be a wrong password. If it happens to everybody, check " +
                "the service principal name of this server (setspn), its clock, and on Linux the keytab file of KRB5_KTNAME", failure.Message);
        else
            log.LogWarning(failure, "A Windows account could not be checked. On Linux, look whether the Kerberos library is installed " +
                "(libgssapi-krb5-2 or krb5-libs) and whether the application can read the keytab file of KRB5_KTNAME");
    }

    /// <summary>Logs why somebody was not let in whose Windows account is known.</summary>
    /// <param name="account">The account; null when it does not say who it is.</param>
    /// <param name="error">What went wrong.</param>
    public void LogNotAccepted(WindowsAccount? account, ProviderLoginError error) =>
        log.LogInformation("The Windows account {Account} was not let in: {Reason}",
            RequestUrlRedactor.EncodeControlCharacters(account?.Name ?? "of somebody"), error switch
            {
                ProviderLoginError.Unavailable => "the directory does not answer. A line before this one says why",
                ProviderLoginError.AccountDisabled => "it is disabled, here or in the directory",
                ProviderLoginError.SetupNotDone => "there is no administrator yet, so nobody else gets an account",
                _ => "it is not from the domain of LoginSettings:Windows:Domain, or the directory does not have it below " +
                    "LoginSettings:Directory:LdapRoot"
            });

    /// <summary>Logs a failure in the application itself.</summary>
    public ProviderLoginError LogOwn(Exception failure)
    {
        log.LogError(failure, "Somebody has a Windows account that was accepted, but could not be signed in");
        return ProviderLoginError.Failed;
    }
}
