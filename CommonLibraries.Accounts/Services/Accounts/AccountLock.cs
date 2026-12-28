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
    public static Task<Account?> LockAccountAsync(this IAccountsDbContext db, Guid accountId, CancellationToken cancelToken) =>
        db.LockAccountsAsync(accountId, [], cancelToken);

    /// <summary>
    /// Locks an account together with others that change with it, always in the same order. If two requests each locked their own account
    /// first and then that of the other one, both would wait forever. Find the others before the transaction begins: from its first read on,
    /// MySQL shows a transaction what was there at that time, and not what the lock waited for.
    /// </summary>
    /// <returns>The first account, or null when there is none any more.</returns>
    public static async Task<Account?> LockAccountsAsync(this IAccountsDbContext db, Guid accountId, IReadOnlyList<Guid> others,
        CancellationToken cancelToken)
    {
        // Changes nothing, but takes the lock on every engine. One by one, because the database would choose the order itself.
        foreach (var id in others.Append(accountId).Order())
            await db.Accounts.Where(a => a.Id == id).ExecuteUpdateAsync(set => set.SetProperty(a => a.UserName, a => a.UserName), cancelToken);

        return await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, cancelToken);
    }
}
