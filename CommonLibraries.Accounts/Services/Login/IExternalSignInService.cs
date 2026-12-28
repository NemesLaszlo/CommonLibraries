using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login;

/// <summary>Begins the session of somebody whom the directory or a provider has identified.</summary>
internal interface IExternalSignInService
{
    /// <summary>
    /// Begins a session, when this person may sign in to the account at this moment. What was read before does not count: in the meantime
    /// the account can have been disabled, or a new password can have ended all sessions and taken the login away.
    /// </summary>
    /// <param name="context">The request, which gets the cookie.</param>
    /// <param name="accountId">The account.</param>
    /// <param name="identity">Who the person is in the directory or at the provider.</param>
    /// <param name="limit">After this time the session ends. When null, <see cref="LoginSettings.SessionDuration"/> counts.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>False when the account is disabled, or this login does not open it any more.</returns>
    Task<bool> BeginAsync(HttpContext context, Guid accountId, ExternalIdentity identity, TimeSpan? limit, CancellationToken cancelToken);
}
