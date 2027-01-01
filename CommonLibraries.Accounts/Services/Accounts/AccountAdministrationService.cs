using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Accounts.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountAdministrationService(IAccountsDbContext db, AppPermissions permissions, HeldPermissions held,
    ISessionService sessions, IAccountTokenService tokens, IAccountEventService events, IAccountDeletionService deletion,
    IOptions<LoginSettings> login, IAccountErrors errors, TimeProvider clock) : IAccountAdministrationService
{
    // Some databases do not tell upper and lower case apart, so two names that differ only in that are one row.
    private static readonly StringComparer sameName = StringComparer.OrdinalIgnoreCase;

    public async Task SetPermissionsAsync(Guid actorId, Guid accountId, IEnumerable<string> names, CancellationToken cancelToken)
    {
        var wanted = toStore(names);
        await using var transaction = await db.BeginAsync(cancelToken);
        await lockAsync(actorId, accountId, AppPermissions.SuperAdmin, cancelToken);
        var stored = await db.AccountPermissions.Where(p => p.AccountId == accountId).ToArrayAsync(cancelToken);
        var given = stored.Where(p => p.Source == AccountPermissionSource.Administrator).ToArray();
        var added = wanted.Except(given.Select(p => p.Permission), sameName).ToArray();
        var removed = given.Where(p => !wanted.Contains(p.Permission, sameName)).ToArray();
        // What the settings or the directory give too was there before, and stays.
        var others = stored.Except(given).Select(p => p.Permission).ToArray();
        var (got, lost) = (added.Except(others, sameName).ToArray(), removed.Select(p => p.Permission).Except(others, sameName).ToArray());
        if (lost.Contains(AppPermissions.SuperAdmin, sameName))
            await db.KeepOneAdministratorAsync(accountId, errors, cancelToken);

        db.AccountPermissions.RemoveRange(removed);
        db.AccountPermissions.AddRange(added.Select(p => new AccountPermission { AccountId = accountId, Permission = p }));
        await db.SaveChangesAsync(cancelToken);
        if (got.Length > 0)
            await tokens.EndHandedOverAsync(accountId, cancelToken);
        if (got.Length + lost.Length > 0)
            await events.RaiseAsync(new AccountEvent(AccountEventKind.PermissionsChanged, accountId)
            {
                ActorId = actorId,
                PermissionsAdded = got,
                PermissionsRemoved = lost,
                PermissionSource = AccountPermissionSource.Administrator
            }, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
    }

    public async Task SetDisabledAsync(Guid actorId, Guid accountId, bool disabled, CancellationToken cancelToken)
    {
        await using var transaction = await db.BeginAsync(cancelToken);
        var account = await lockAsync(actorId, accountId, AppPermissions.UserAdmin, cancelToken);
        if (account.Disabled == disabled)
            return;
        if (disabled)
        {
            if ((await heldByAsync(accountId, cancelToken)).Contains(AppPermissions.SuperAdmin))
                await db.KeepOneAdministratorAsync(accountId, errors, cancelToken);
            await sessions.EndAllAsync(accountId, cancelToken);
            await tokens.EndAsync(t => t.AccountId == accountId, cancelToken);
        }
        await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, disabled), cancelToken);
        var kind = disabled ? AccountEventKind.Disabled : AccountEventKind.Enabled;
        await events.RaiseAsync(new AccountEvent(kind, accountId) { ActorId = actorId }, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
    }

    public async Task<string> CreateResetTokenAsync(Guid actorId, Guid accountId, CancellationToken cancelToken)
    {
        await using var transaction = await db.BeginAsync(cancelToken);
        var account = await lockAsync(actorId, accountId, AppPermissions.UserAdmin, cancelToken);
        if (!login.Value.Local.Enabled || account.Source != AccountSource.Local)
            throw errors.Create(AccountError.NotAllowed, "This account does not sign in with a password of this application");
        var token = await tokens.CreateAsync(accountId, AccountTokenPurpose.ResetPassword, null, cancelToken);
        await events.RaiseAsync(new AccountEvent(AccountEventKind.PasswordResetByAdministrator, accountId) { ActorId = actorId }, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
        return token;
    }

    public Task DeleteAsync(Guid actorId, Guid accountId, CancellationToken cancelToken) => actorId == accountId
        ? throw errors.Create(AccountError.NotAllowed, "Delete your own account on its own page, where you are asked for the password")
        : deletion.DeleteAsync(accountId, actorId, () => checkActorAsync(actorId, accountId, AppPermissions.UserAdmin, cancelToken), cancelToken);

    /// <summary>Lets one change of an administrator at a time in, and checks that the actor may make it. Goes first in the transaction.</summary>
    private async Task<Account> lockAsync(Guid actorId, Guid accountId, string needed, CancellationToken cancelToken)
    {
        await db.LockAdministratorsAsync(clock, cancelToken);
        var account = await db.LockAccountAsync(accountId, cancelToken) ?? throw errors.Create(AccountError.NotFound, "There is no such account");
        await checkActorAsync(actorId, accountId, needed, cancelToken);
        return account;
    }

    private async Task checkActorAsync(Guid actorId, Guid accountId, string needed, CancellationToken cancelToken)
    {
        // Otherwise a link to a new password would be a way to get the permissions of this account. A name that this version of the
        // application does not know counts too: on another server, or after the next update, it can mean something.
        if (await db.AccountPermissions.AnyAsync(p => p.AccountId == accountId, cancelToken))
            needed = AppPermissions.SuperAdmin;
        if (!await db.Accounts.AnyAsync(a => a.Id == actorId && !a.Disabled, cancelToken)
            || !(await heldByAsync(actorId, cancelToken)).Contains(needed))
            throw errors.Create(AccountError.NotAllowed, needed == AppPermissions.SuperAdmin
                ? "Only an administrator can do this"
                : "This is not allowed");
    }

    private async Task<string[]> heldByAsync(Guid accountId, CancellationToken cancelToken) =>
        held.Of(await db.AccountPermissions.Where(p => p.AccountId == accountId).Select(p => p.Permission).ToArrayAsync(cancelToken));

    /// <summary>The names as the application writes them, without those that another one includes.</summary>
    private string[] toStore(IEnumerable<string> names)
    {
        var found = names.Select(name => permissions.Find(name ?? "")
            ?? throw errors.Create(AccountError.InvalidInput, "There is no such permission", new { permission = name })).Distinct().ToArray();
        return [.. found.Where(p => p != AppPermissions.Public && !found.Any(other => permissions.IncludedIn(other).Contains(p)))];
    }
}
