using System.Linq.Expressions;
using CommonLibraries.Accounts.Models.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Sessions;

internal sealed class SessionService(IAccountsDbContext db, SessionStore store, IAuthenticationSchemeProvider schemes,
    IHttpContextAccessor http, TimeProvider clock) : ISessionService
{
    // The database says when a session ends, and use moves that, also use without a response that could renew the cookie, such as a
    // call to a hub. So the cookie lasts as long as browsers keep one.
    private static readonly TimeSpan cookieDuration = TimeSpan.FromDays(400);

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

    public async Task<bool> EndAsync(Guid accountId, Guid sessionId, CancellationToken cancelToken = default) =>
        await endAsync(s => s.Id == sessionId && s.AccountId == accountId, u => u.SessionId == sessionId, cancelToken) > 0;

    public Task EndAllAsync(Guid accountId, CancellationToken cancelToken = default) =>
        endAsync(s => s.AccountId == accountId, u => u.AccountId == accountId, cancelToken);

    private async Task<int> endAsync(Expression<Func<AccountSession, bool>> which, Func<SignedInUser, bool> whichHere, CancellationToken cancelToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var ended = await db.AccountSessions.Where(which).Where(s => s.Revoked == null && s.Ends > now)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Revoked, now), cancelToken);
        store.Forget(whichHere);
        // In a transaction, other requests see the sessions as they were until the commit, and this server would remember that. The
        // answer goes out after the commit. A job has no answer: then these sessions can last for SessionCheckInterval.
        if (http.HttpContext?.Response is { HasStarted: false } response)
            response.OnStarting(() =>
            {
                store.Forget(whichHere);
                return Task.CompletedTask;
            });
        return ended;
    }
}
