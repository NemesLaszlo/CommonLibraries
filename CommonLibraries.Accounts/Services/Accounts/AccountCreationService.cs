using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountCreationService(IAccountsDbContext db, IAccountEventService events, IAccountErrors errors,
    TimeProvider clock) : IAccountCreationService
{
    public Task<bool> IsSetupDoneAsync(CancellationToken cancelToken) =>
        db.AccountStates.AnyAsync(s => s.Name == AccountState.SetupDone, cancelToken);

    public async Task<Guid> CreateAsync(NewAccount account, FirstAdministrator first, Func<Guid, Task>? saveMore, CancellationToken cancelToken)
    {
        var wished = account.UserName;
        while (true)
        {
            var isFirst = first != FirstAdministrator.Never && !await IsSetupDoneAsync(cancelToken);
            if (first == FirstAdministrator.Always && !isFirst)
                throw errors.Create(AccountError.NotAllowed, "There is an administrator already");
            if (account.TakesFreeName)
                account = account with { UserName = await freeNameAsync(wished, cancelToken) };
            else
                await refuseTakenNameAsync(account.UserName, cancelToken);
            try
            {
                return await createAsync(account, isFirst, saveMore, cancelToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation())
            {
                db.ForgetChanges();
                if (account.TakesFreeName && await isTakenAsync(account.UserName, cancelToken))
                    continue;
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
            PasswordHash = account.PasswordHash,
            Created = clock.GetUtcNow().UtcDateTime
        });
        var given = account.Permissions.Distinct().ToList();
        // Not when the settings or the directory say it already: they also take it away again.
        if (isFirst && given.All(p => p.Permission != AppPermissions.SuperAdmin))
            given.Add(new DirectoryPermission(AppPermissions.SuperAdmin, AccountPermissionSource.Administrator));
        db.AccountPermissions.AddRange(given.Select(p => new AccountPermission { AccountId = id, Permission = p.Permission, Source = p.Source }));
        await db.SaveChangesAsync(cancelToken);
        if (saveMore != null)
            await saveMore(id);

        await events.RaiseAsync(new AccountEvent(isFirst ? AccountEventKind.FirstAdministrator : AccountEventKind.Created, id)
        {
            ActorId = id,
            PermissionsAdded = [.. given.Select(p => p.Permission).Distinct()]
        }, cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
        return id;
    }

    private async Task refuseTakenNameAsync(string userName, CancellationToken cancelToken)
    {
        if (await isTakenAsync(userName, cancelToken))
            throw errors.Create(AccountError.UserNameTaken, "This user name is taken");
    }

    private Task<bool> isTakenAsync(string userName, CancellationToken cancelToken)
    {
        var key = ComparisonForm.Of(userName);
        return db.Accounts.AnyAsync(a => a.UserNameKey == key, cancelToken);
    }

    private async Task<string> freeNameAsync(string wished, CancellationToken cancelToken)
    {
        var names = FreeUserName.LikeThis(wished).Select(name => (Name: name, Key: ComparisonForm.Of(name))).ToArray();
        var keys = names.Select(n => n.Key).ToArray();
        var taken = await db.Accounts.Where(a => keys.Contains(a.UserNameKey)).Select(a => a.UserNameKey).ToArrayAsync(cancelToken);
        return names.First(n => !taken.Contains(n.Key)).Name;
    }
}
