using System.Security.Claims;
using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountDeletionService(IAccountsDbContext db, SessionStore sessions, IAccountEventService events, IAccountErrors errors,
    TimeProvider clock, ILogger<AccountDeletionService> log, IAccountDataEraser? eraser = null) : IAccountDeletionService
{
    private const int MostTries = 3;

    private string eraserName => eraser?.GetType().Name ?? $"An {nameof(IAccountDataEraser)}";

    public Task DeleteOwnAsync(ClaimsPrincipal user, CancellationToken cancelToken)
    {
        var (accountId, sessionId) = (SignedInUser.AccountOf(user)!.Value, SignedInUser.SessionOf(user));
        return deleteAsync(accountId, accountId, AccountError.NotSignedIn, async () =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            if (!await db.AccountSessions.AnyAsync(s => s.Id == sessionId && s.Revoked == null && s.Ends > now
                && db.Accounts.Any(a => a.Id == accountId && !a.Disabled), cancelToken))
                throw errors.Create(AccountError.NotSignedIn, "Sign in first");
        }, cancelToken);
    }

    public Task DeleteAsync(Guid accountId, Guid? actorId, Func<Task>? check, CancellationToken cancelToken) =>
        deleteAsync(accountId, actorId, AccountError.NotFound, check, cancelToken);

    private async Task deleteAsync(Guid accountId, Guid? actorId, AccountError whenGone, Func<Task>? check, CancellationToken cancelToken)
    {
        for (var tries = 1; ; tries++)
            try
            {
                await deleteRowsAsync(accountId, actorId, whenGone, check, cancelToken);
                break;
            }
            catch (Exception ex) when (ex.IsForeignKeyViolation() || ex.IsDeadlock())
            {
                db.ForgetChanges();
                if (tries < MostTries)
                    continue;
                log.LogError(ex, "Account {Account} was not deleted in {Count} tries, because others changed rows that belong to it. When " +
                    "this happens each time, {Eraser} has to delete the rows that the error of the database names", accountId, MostTries, eraserName);
                throw errors.Create(AccountError.DeletionBusy, "The account is in use at this moment. Try again");
            }
        // Only now: in the transaction, another request could still have read the sessions, and this server would remember them.
        sessions.Forget(u => u.AccountId == accountId);
        await eraseFilesAsync(accountId);
    }

    private async Task deleteRowsAsync(Guid accountId, Guid? actorId, AccountError whenGone, Func<Task>? check, CancellationToken cancelToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await db.LockAdministratorsAsync(clock, cancelToken);
        var account = await db.LockAccountAsync(accountId, cancelToken) ?? throw errors.Create(whenGone, "There is no such account");
        if (check != null)
            await check();
        if (await db.AccountPermissions.AnyAsync(p => p.AccountId == accountId && p.Permission == AppPermissions.SuperAdmin, cancelToken))
            await db.KeepOneAdministratorAsync(accountId, errors, cancelToken);
        // From here on nobody can add a row with a foreign key to the account: they wait, and then it is gone. PostgreSQL does that only
        // after a change in a unique column. The value is never the hash of a name.
        await db.Accounts.Where(a => a.Id == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.UserNameKey, accountId.ToString("N")), cancelToken);

        if (eraser != null)
            await eraser.EraseRowsAsync(accountId, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await events.RaiseAsync(new AccountEvent(AccountEventKind.Deleted, accountId) { ActorId = actorId }, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        if (await db.FindRowsOfAsync(accountId, cancelToken) is { Length: > 0 } left)
            throw new InvalidOperationException($"Account {accountId} was not deleted, because these columns still have it: " +
                $"{string.Join(", ", left)}. {eraserName} has to delete the rows or to empty the columns. A column without a foreign key that " +
                $"keeps the id on purpose says so in the model with {nameof(DeletedAccountExtensions.KeepsDeletedAccount)}().");
        // Failed sign-ins have the name.
        await db.AccountAttempts.Where(a => a.NameKey == account.UserNameKey).ExecuteDeleteAsync(cancelToken);
        await db.Accounts.Where(a => a.Id == accountId).ExecuteDeleteAsync(cancelToken);
        // Not cancelled any more: nobody would know whether the account is gone.
        await transaction.CommitAsync(CancellationToken.None);
    }

    private async Task eraseFilesAsync(Guid accountId)
    {
        if (eraser == null)
            return;
        try
        {
            await eraser.EraseFilesAsync(accountId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Account {Account} is deleted, but {Eraser} could not delete its files. Check the file store. A job of the " +
                "application has to delete them later", accountId, eraserName);
        }
    }
}
