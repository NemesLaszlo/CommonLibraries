using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Login;

internal sealed class ExternalSignInService(IAccountsDbContext db, ISessionService sessions) : IExternalSignInService
{
    public async Task<bool> BeginAsync(HttpContext context, Guid accountId, ExternalIdentity identity, TimeSpan? limit, CancellationToken cancelToken)
    {
        // The request keeps the answer. In the transaction, another connection would look for the session of the browser, and wait for this one.
        await context.AuthenticateAsync(SignedInUser.Scheme);
        var key = identity.Key;
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        if (await db.LockAccountAsync(accountId, cancelToken) is not { Disabled: false }
            || !await db.AccountLogins.AnyAsync(l => l.AccountId == accountId && l.IdentityKey == key, cancelToken))
            return false;
        await sessions.SignInAsync(context, accountId, limit);
        await transaction.CommitAsync(cancelToken);
        return true;
    }
}
