using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.AspNetCore.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>Turns everything that can go wrong into one answer for the person and one line in the log.</summary>
internal sealed class ProviderFailures(ILogger<ProviderFailures> log)
{
    private const int LongestReason = 500;

    /// <summary>Logs a failure at or with the provider. A token or code is never in the line.</summary>
    public ProviderLoginError Log(HttpContext context, LoginProvider provider, Exception failure)
    {
        var (error, reason) = explain(failure, context);
        switch (error)
        {
            case ProviderLoginError.Canceled:
                log.LogInformation("Nobody was signed in with {Provider}: {Reason}. If somebody cannot get in who should, give them access to the " +
                    "application at the provider", provider.Label, reason);
                break;
            case ProviderLoginError.Expired:
                log.LogInformation("Nobody was signed in with {Provider}: {Reason}. The person can begin again. If it happens to everybody, look " +
                    "whether HttpSettings:PublicUrl is the address that browsers show", provider.Label, reason);
                break;
            case ProviderLoginError.Unavailable:
                log.LogWarning("Nobody can sign in with {Provider} now: {Reason}. Check that this server reaches the provider, and that " +
                    "{Section} is right", provider.Label, reason, provider.Section);
                break;
            case ProviderLoginError.Refused:
                log.LogWarning("{Provider} refuses this application, so nobody can sign in there: {Reason}. Compare {Section} with the " +
                    "application at the provider. If it worked before, the secret has probably expired: make a new one there and set AppSecret",
                    provider.Label, reason, provider.Section);
                break;
            default:
                log.LogWarning("Nobody was signed in with {Provider}, because its answer cannot be used: {Reason}. If it happens again, " +
                    "compare {Section} with the application at the provider", provider.Label, reason, provider.Section);
                break;
        }
        return error;
    }

    /// <summary>Logs a failure after the provider has said who it is: in the token, or in the accounts of this application.</summary>
    public ProviderLoginError LogOwn(HttpContext context, LoginProvider provider, Exception failure)
    {
        if (failure is ProviderLoginException || context.RequestAborted.IsCancellationRequested)
            return Log(context, provider, failure);
        log.LogError(failure, "Somebody signed in with {Provider}, but their account could not be used", provider.Label);
        return ProviderLoginError.Failed;
    }

    /// <summary>Logs what the application did not do for somebody whom the provider knows.</summary>
    public void LogNotAccepted(LoginProvider provider, ProviderLoginError error) =>
        log.LogInformation("Somebody signed in with {Provider}, but {Reason}", provider.Label, error switch
        {
            ProviderLoginError.NewUsersNotAllowed => $"has no account here, and {provider.Section}:AllowNewUsers is false",
            ProviderLoginError.SetupNotDone => "there is no administrator yet, so nobody else gets an account",
            ProviderLoginError.AccountDisabled => "the account is disabled, here or in the directory",
            ProviderLoginError.EmailTaken => "the new account has no email address, because it belongs to another account",
            ProviderLoginError.LinkedToAnotherAccount => "this login belongs to another account, so it was not linked",
            ProviderLoginError.AlreadyLinked => "the account has another login of this provider, so this one was not linked",
            _ => "the session that began to link this login has ended"
        });

    /// <summary>Logs that somebody asked for a provider that is not on. Anybody can ask for any name.</summary>
    public ProviderLoginError LogNotEnabled(string name)
    {
        log.LogInformation("Somebody asked for a login with '{Provider}', which is not switched on", inOneLine(name));
        return ProviderLoginError.NotEnabled;
    }

    private static (ProviderLoginError Error, string Reason) explain(Exception failure, HttpContext context) => failure switch
    {
        _ when context.RequestAborted.IsCancellationRequested => (ProviderLoginError.Canceled, "the browser did not wait for the answer"),
        ProviderLoginException known => (known.Error, inOneLine(known.Message)),
        OpenIdConnectProtocolException { Data: var data } when data["error"] is string code =>
            (errorOf(code), inOneLine($"it said '{code}', {data["error_description"]}")),
        SecurityTokenExpiredException or SecurityTokenNotYetValidException => (ProviderLoginError.Failed,
            "the token is too old or from the future. Probably the clock of this server is wrong: set it from a time server"),
        // The handler asks for the new keys now, so the next login works. Mostly the provider shows them long before it uses them.
        SecurityTokenSignatureKeyNotFoundException => (ProviderLoginError.Unavailable,
            "it signs with a new key that this server does not know yet. The new keys are being fetched"),
        HttpRequestException or IOException or OperationCanceledException => (ProviderLoginError.Unavailable, inOneLine(failure.GetBaseException().Message)),
        _ => (ProviderLoginError.Failed, nameOf(failure))
    };

    private static ProviderLoginError errorOf(string code) => code switch
    {
        "access_denied" => ProviderLoginError.Canceled,
        // The code was used before, or is too old.
        "invalid_grant" => ProviderLoginError.Expired,
        "server_error" or "temporarily_unavailable" => ProviderLoginError.Unavailable,
        _ => ProviderLoginError.Refused
    };

    // The message can have the token in it, so only the type and the number of the message are written.
    private static string nameOf(Exception failure) =>
        failure.Message.Split(':')[0] is ['I', 'D', 'X', ..] and { Length: 8 } number ? $"{failure.GetType().Name} {number}" : failure.GetType().Name;

    // The provider wrote this, or somebody who pretends to be it.
    private static string inOneLine(string text)
    {
        var line = RequestUrlRedactor.EncodeControlCharacters(RequestUrlRedactor.RedactUrlsIn(text).ReplaceLineEndings(" "));
        return (line.Length > LongestReason ? line[..LongestReason] : line).TrimEnd('.', ' ');
    }
}
