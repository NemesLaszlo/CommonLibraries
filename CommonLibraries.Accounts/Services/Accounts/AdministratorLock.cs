using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Puts requests that can take away an administrator one after the other, so that one always stays.</summary>
internal static class AdministratorLock
{
    /// <summary>
    /// Makes others who call this wait until the transaction ends. Call it first in a transaction, before <see cref="AccountLock"/>.
    /// Otherwise two servers could each take away one of the last two administrators.
    /// </summary>
    public static Task LockAdministratorsAsync(this IAccountsDbContext db, TimeProvider clock, CancellationToken cancelToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.AccountStates.Where(s => s.Name == AccountState.Administrators)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Changed, now), cancelToken);
    }

    /// <summary>True when somebody else is an administrator and can sign in. It counts only after <see cref="LockAdministratorsAsync"/>.</summary>
    public static Task<bool> HasOtherAdministratorAsync(this IAccountsDbContext db, Guid accountId, CancellationToken cancelToken) =>
        db.AccountPermissions.AnyAsync(p => p.Permission == AppPermissions.SuperAdmin && p.AccountId != accountId
            && db.Accounts.Any(a => a.Id == p.AccountId && !a.Disabled), cancelToken);

    /// <summary>Call it before an administrator goes, after <see cref="LockAdministratorsAsync"/>.</summary>
    /// <exception cref="AppException"><see cref="AccountError.LastAdministrator"/>: nobody else is one and can sign in.</exception>
    public static async Task KeepOneAdministratorAsync(this IAccountsDbContext db, Guid accountId, IAccountErrors errors,
        CancellationToken cancelToken)
    {
        if (!await db.HasOtherAdministratorAsync(accountId, cancelToken))
            throw errors.Create(AccountError.LastAdministrator, "This is the last administrator. Make somebody else one first");
    }
}
