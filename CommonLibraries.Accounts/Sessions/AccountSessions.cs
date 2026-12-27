using System.Linq.Expressions;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Sessions;

/// <summary>Begins and ends sessions. It uses the context of the request, so it can be part of a transaction.</summary>
internal sealed class AccountSessions(IAccountsDbContext db, SessionStore store, IAuthenticationSchemeProvider schemes, TimeProvider clock)
{
    // The database says when a session ends, and use moves that, also use without a response that could renew the cookie, such as a
    // call to a hub. So the cookie lasts as long as browsers keep one.
    private static readonly TimeSpan cookieDuration = TimeSpan.FromDays(400);

    /// <summary>
    /// Signs an account in, for every login method. The caller has checked that it may sign in. A session that the browser already
    /// has ends.
    /// </summary>
    /// <param name="context">The request, which gets the cookie.</param>
    /// <param name="accountId">The account.</param>
    /// <param name="limit">
    /// After this time the session ends, also when it is in use. When null, it ends after <see cref="LoginSettings.SessionDuration"/>
    /// without use.
    /// </param>
    public async Task SignInAsync(HttpContext context, Guid accountId, TimeSpan? limit = null)
    {
        var current = await context.AuthenticateAsync(SignedInUser.Scheme);
        if (SignedInUser.SessionOf(current.Principal) is { } old)
            await endAsync(s => s.Id == old, u => u.SessionId == old);

        SessionStore.IgnoreCookieOf(context);
        // The handler of this request has read the old session already, so a new one signs in.
        var handler = (IAuthenticationSignInHandler)(await new AuthenticationHandlerProvider(schemes).GetHandlerAsync(context, SignedInUser.Scheme))!;
        await handler.SignInAsync(SignedInUser.PrincipalOf(accountId), new AuthenticationProperties
        {
            IsPersistent = true,
            AllowRefresh = limit == null,
            ExpiresUtc = clock.GetUtcNow() + (limit ?? cookieDuration)
        });
    }

    /// <summary>Ends one session of an account. False when the account has no such session.</summary>
    public async Task<bool> EndAsync(Guid accountId, Guid sessionId, CancellationToken cancelToken = default) =>
        await endAsync(s => s.Id == sessionId && s.AccountId == accountId, u => u.SessionId == sessionId, cancelToken) > 0;

    /// <summary>Ends all sessions of an account.</summary>
    public Task EndAllAsync(Guid accountId, CancellationToken cancelToken = default) =>
        endAsync(s => s.AccountId == accountId, u => u.AccountId == accountId, cancelToken);

    private async Task<int> endAsync(Expression<Func<AccountSession, bool>> which, Func<SignedInUser, bool> whichHere, CancellationToken cancelToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var ended = await db.AccountSessions.Where(which).Where(s => s.Revoked == null && s.Ends > now)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Revoked, now), cancelToken);
        store.Forget(whichHere);
        return ended;
    }
}
