using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Users;

/// <summary>An account to create.</summary>
/// <param name="UserName">The name to sign in with. The caller has checked how it looks.</param>
internal sealed record NewAccount(string UserName)
{
    /// <summary>Where the user comes from.</summary>
    public AccountSource Source { get; init; }

    /// <summary>The name to show; the user name when empty.</summary>
    public string? DisplayName { get; init; }

    /// <summary>The address. Nobody has proved it yet, so it is not reserved.</summary>
    public string? Email { get; init; }

    /// <summary>The hash of the password, or null when the user has none here.</summary>
    public string? PasswordHash { get; init; }
}

/// <summary>Whether a new account becomes the first administrator.</summary>
internal enum FirstAdministrator
{
    /// <summary>No.</summary>
    Never,

    /// <summary>Yes, or there is no account, as with the form for the setup.</summary>
    Always,

    /// <summary>When there was none before; otherwise it becomes an ordinary account.</summary>
    IfNone
}

/// <summary>Creates accounts, for every way to get one.</summary>
internal sealed class AccountCreation(IAccountsDbContext db, AccountEventSender events, IAccountErrors errors, TimeProvider clock)
{
    /// <summary>True once the first administrator was created. It never becomes false again.</summary>
    public Task<bool> IsSetupDoneAsync(CancellationToken cancelToken) =>
        db.AccountStates.AnyAsync(s => s.Name == AccountState.SetupDone, cancelToken);

    /// <summary>Creates an account in a transaction of its own. In the event, the person is their own actor.</summary>
    /// <param name="account">The account.</param>
    /// <param name="first">Whether it becomes the first administrator.</param>
    /// <param name="saveMore">
    /// Saves what belongs to the account, in the same transaction. It can run again, after nothing of the first time was kept.
    /// </param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>The id of the account.</returns>
    /// <exception cref="AppException">The user name is taken, or somebody else has become the first administrator.</exception>
    public async Task<Guid> CreateAsync(NewAccount account, FirstAdministrator first, Func<Guid, Task>? saveMore, CancellationToken cancelToken)
    {
        while (true)
        {
            var isFirst = first != FirstAdministrator.Never && !await IsSetupDoneAsync(cancelToken);
            if (first == FirstAdministrator.Always && !isFirst)
                throw errors.Create(AccountError.NotAllowed, "There is an administrator already");
            await refuseTakenNameAsync(account.UserName, cancelToken);
            try
            {
                return await createAsync(account, isFirst, saveMore, cancelToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation())
            {
                db.ForgetChanges();
                await refuseTakenNameAsync(account.UserName, cancelToken);
                // When somebody else became the first administrator at this moment, the next round sees that. Otherwise a row of the
                // application is the reason, and a second try would not help.
                if (!isFirst || !await IsSetupDoneAsync(cancelToken))
                    throw;
            }
        }
    }

    private async Task<Guid> createAsync(NewAccount account, bool isFirst, Func<Guid, Task>? saveMore, CancellationToken cancelToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        if (isFirst)
        {
            // The key is always the same, so of two people at once one waits here for the other, also on another server.
            db.AccountStates.Add(new AccountState { Name = AccountState.SetupDone, Changed = clock.GetUtcNow().UtcDateTime });
            await db.SaveChangesAsync(cancelToken);
        }
        var id = Guid.NewGuid();
        var email = string.IsNullOrWhiteSpace(account.Email) ? null : account.Email;
        db.Accounts.Add(new Account
        {
            Id = id,
            Source = account.Source,
            UserName = account.UserName,
            UserNameKey = ComparisonForm.Of(account.UserName),
            Email = email,
            EmailKey = email == null ? null : ComparisonForm.Of(email),
            DisplayName = string.IsNullOrWhiteSpace(account.DisplayName) ? account.UserName : account.DisplayName.Trim(),
            PasswordHash = account.PasswordHash
        });
        if (isFirst)
            db.AccountPermissions.Add(new AccountPermission
            {
                AccountId = id,
                Permission = AppPermissions.SuperAdmin,
                Source = AccountPermissionSource.Administrator
            });
        await db.SaveChangesAsync(cancelToken);
        if (saveMore != null)
            await saveMore(id);

        await events.RaiseAsync(new AccountEvent(isFirst ? AccountEventKind.FirstAdministrator : AccountEventKind.Created, id)
        {
            ActorId = id,
            PermissionsAdded = isFirst ? [AppPermissions.SuperAdmin] : []
        }, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
        return id;
    }

    private async Task refuseTakenNameAsync(string userName, CancellationToken cancelToken)
    {
        var key = ComparisonForm.Of(userName);
        if (await db.Accounts.AnyAsync(a => a.UserNameKey == key, cancelToken))
            throw errors.Create(AccountError.UserNameTaken, "This user name is taken");
    }
}
