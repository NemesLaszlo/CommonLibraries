using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Puts requests that change the same account one after the other.</summary>
internal static class AccountLock
{
    /// <summary>
    /// Makes others who want to change this account wait until the transaction ends, and reads it. When another request had it first, this
    /// one waits, and everything that is read from here on is what that one left. Call it first in a transaction.
    /// </summary>
    /// <returns>The account, or null when there is none any more.</returns>
    public static async Task<Account?> LockAccountAsync(this IAccountsDbContext db, Guid accountId, CancellationToken cancelToken)
    {
        // Changes nothing, but takes the lock on every engine.
        await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.UserName, a => a.UserName), cancelToken);
        return await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, cancelToken);
    }
}
