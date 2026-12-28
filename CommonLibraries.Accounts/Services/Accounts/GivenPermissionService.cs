using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class GivenPermissionService(IAccountsDbContext db, IAccountEventService events, TimeProvider clock,
    ILogger<GivenPermissionService> log) : IGivenPermissionService
{
    private static readonly AccountPermissionSource[] sources = [AccountPermissionSource.Settings, AccountPermissionSource.Directory];

    public async Task UpdateAsync(Guid accountId, IReadOnlyCollection<DirectoryPermission> given, CancellationToken cancelToken)
    {
        // Mostly nothing has changed, and then nobody has to wait.
        var before = await ofAccount(accountId).AsNoTracking().ToArrayAsync(cancelToken);
        if (before.Where(isGiven).Select(formOf).ToHashSet().SetEquals(given))
            return;

        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await db.LockAdministratorsAsync(clock, cancelToken);
        // In the same order as an administrator who changes this account, or each could wait for the other. It can be deleted by now.
        if (await db.LockAccountAsync(accountId, cancelToken) == null)
            return;
        var stored = await ofAccount(accountId).ToArrayAsync(cancelToken);
        var removed = stored.Where(p => isGiven(p) && !given.Contains(formOf(p))).ToArray();
        if (losesAdministrator(stored, removed, given) && !await db.HasOtherAdministratorAsync(accountId, cancelToken))
        {
            removed = [.. removed.Where(p => p.Permission != AppPermissions.SuperAdmin)];
            log.LogWarning("The settings and the directory do not make account {Account} an administrator any more, but it is the last one, so " +
                "it stays one. Make somebody else an administrator; then the next check takes it away", accountId);
        }
        var added = given.Distinct().Except(stored.Select(formOf)).ToArray();
        db.AccountPermissions.RemoveRange(removed);
        db.AccountPermissions.AddRange(added.Select(p => new AccountPermission { AccountId = accountId, Permission = p.Permission, Source = p.Source }));
        await db.SaveChangesAsync(cancelToken);
        foreach (var change in changesOf(accountId, stored, removed, added))
            await events.RaiseAsync(change, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
    }

    /// <summary>
    /// One event for each source. The same can come from several sources, so only what the account did not have before, or does not
    /// have any more, is a change.
    /// </summary>
    private static IEnumerable<AccountEvent> changesOf(Guid accountId, AccountPermission[] stored, AccountPermission[] removed, DirectoryPermission[] added)
    {
        var had = stored.Select(p => p.Permission).ToHashSet();
        var has = stored.Except(removed).Select(p => p.Permission).Concat(added.Select(p => p.Permission)).ToHashSet();
        foreach (var source in sources)
        {
            // Add is false for what the set has already, also when the other source has just put it there.
            var got = added.Where(p => p.Source == source).Select(p => p.Permission).Where(had.Add).ToArray();
            var lost = removed.Where(p => p.Source == source).Select(p => p.Permission).Where(has.Add).ToArray();
            if (got.Length + lost.Length > 0)
                yield return new AccountEvent(AccountEventKind.PermissionsChanged, accountId) { PermissionsAdded = got, PermissionsRemoved = lost, PermissionSource = source };
        }
    }

    private static bool losesAdministrator(AccountPermission[] stored, AccountPermission[] removed, IReadOnlyCollection<DirectoryPermission> given) =>
        removed.Any(p => p.Permission == AppPermissions.SuperAdmin) && !stored.Except(removed).Any(p => p.Permission == AppPermissions.SuperAdmin)
        && !given.Any(p => p.Permission == AppPermissions.SuperAdmin);

    private IQueryable<AccountPermission> ofAccount(Guid accountId) => db.AccountPermissions.Where(p => p.AccountId == accountId);

    private static bool isGiven(AccountPermission permission) => permission.Source != AccountPermissionSource.Administrator;

    private static DirectoryPermission formOf(AccountPermission permission) => new(permission.Permission, permission.Source);
}
