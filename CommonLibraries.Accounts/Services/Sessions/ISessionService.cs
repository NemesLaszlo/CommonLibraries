using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Sessions;

/// <summary>Begins and ends sessions. It uses the context of the request, so it can be part of a transaction.</summary>
internal interface ISessionService
{
    /// <summary>
    /// Signs an account in, for every login method. The caller has checked that it may sign in: for an account that is not new, in the same
    /// transaction and after <see cref="AccountLock"/>. Otherwise somebody could end all sessions between the check and this one. A session
    /// that the browser already has ends.
    /// </summary>
    /// <param name="context">The request, which gets the cookie.</param>
    /// <param name="accountId">The account.</param>
    /// <param name="limit">
    /// After this time the session ends, also when it is in use. When null, it ends after <see cref="LoginSettings.SessionDuration"/>
    /// without use.
    /// </param>
    Task SignInAsync(HttpContext context, Guid accountId, TimeSpan? limit = null);

    /// <summary>Ends one session of an account. False when the account has no such session.</summary>
    Task<bool> EndAsync(Guid accountId, Guid sessionId, CancellationToken cancelToken = default);

    /// <summary>Ends all sessions of an account.</summary>
    Task EndAllAsync(Guid accountId, CancellationToken cancelToken = default);
}
