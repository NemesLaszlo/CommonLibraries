using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Login.Local;

internal sealed class PasswordCheckService(IAccountsDbContext db, IAttemptLimitService limits, IAccountEventService events,
    IAccountErrors errors) : IPasswordCheckService
{
    public async Task<Account> CheckAsync(string userName, string password, string? client)
    {
        var cancelToken = CancellationToken.None;
        var nameKey = ComparisonForm.Of(userName);
        if (await limits.BeginLoginAsync(AccountAttemptKind.LocalLogin, nameKey, client, cancelToken) is not { } attempt)
            throw errors.WrongPassword();
        var account = await db.Accounts.AsNoTracking()
            .SingleOrDefaultAsync(a => a.UserNameKey == nameKey && a.Source == AccountSource.Local, cancelToken);
        if (!Passwords.IsRight(account?.PasswordHash, password, out var isOutdated))
        {
            // Asked for a name without an account too, or the time would tell which names have one.
            var isBlocked = await limits.ReachedLimitAsync(attempt, cancelToken);
            if (isBlocked && account != null)
                await events.RaiseAloneAsync(new AccountEvent(AccountEventKind.SignInBlocked, account.Id), cancelToken);
            throw errors.WrongPassword();
        }

        await limits.SucceedAsync(attempt, cancelToken);
        if (isOutdated)
            account!.PasswordHash = await replaceHashAsync(account, password, cancelToken);
        return account!;
    }

    public async Task<string> CheckOwnAsync(Guid accountId, string password, string? client, CancellationToken cancelToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, cancelToken)
            ?? throw errors.Create(AccountError.NotSignedIn, "Sign in first");
        if (account.PasswordHash == null)
            throw errors.Create(AccountError.NotAllowed, "This account has no password here");
        return (await CheckAsync(account.UserName, password, client)).PasswordHash!;
    }

    public async Task<Account> LockAsync(Guid accountId, string verifiedHash, CancellationToken cancelToken)
    {
        var account = await db.LockAccountAsync(accountId, cancelToken);
        if (account?.PasswordHash != verifiedHash)
            throw errors.WrongPassword();
        return account.Disabled ? throw errors.Create(AccountError.NotAllowed, "This account is disabled") : account;
    }

    /// <summary>Stores a new hash of the same password. Returns the one that is stored then.</summary>
    private async Task<string> replaceHashAsync(Account account, string password, CancellationToken cancelToken)
    {
        var hash = Passwords.Hash(password);
        if (await db.Accounts.Where(a => a.Id == account.Id && a.PasswordHash == account.PasswordHash)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.PasswordHash, hash), cancelToken) > 0)
            return hash;
        // Another sign-in has replaced it at this moment, or there is another password.
        var current = await db.Accounts.Where(a => a.Id == account.Id).Select(a => a.PasswordHash).SingleOrDefaultAsync(cancelToken);
        return Passwords.IsRight(current, password, out _) ? current! : throw errors.WrongPassword();
    }
}
