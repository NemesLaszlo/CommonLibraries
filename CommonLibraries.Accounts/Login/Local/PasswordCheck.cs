using CommonLibraries.Accounts.Database;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Login.Local;

/// <summary>Checks the password of a local account, and counts the wrong ones.</summary>
internal sealed class PasswordCheck(IAccountsDbContext db, AttemptLimits limits, AccountEventSender events, IAccountErrors errors)
{
    /// <summary>
    /// Checks a name and a password. The caller then looks whether the account may sign in. It is not cancelled with the request:
    /// otherwise a stranger who leaves early would not be noticed by the listeners.
    /// </summary>
    /// <exception cref="AppException">
    /// <see cref="AccountError.WrongPassword"/>: there is no such account, the password is wrong, or the client has to wait.
    /// </exception>
    public async Task<Account> CheckAsync(string userName, string password, string? client)
    {
        var cancelToken = CancellationToken.None;
        var nameKey = ComparisonForm.Of(userName);
        if (await limits.BeginLoginAsync(AccountAttemptKind.LocalLogin, nameKey, client, cancelToken) is not { } attempt)
            throw wrongPassword();
        var account = await db.Accounts.AsNoTracking()
            .SingleOrDefaultAsync(a => a.UserNameKey == nameKey && a.Source == AccountSource.Local, cancelToken);
        if (!Passwords.IsRight(account?.PasswordHash, password, out var isOutdated))
        {
            if (account != null && await limits.ReachedLimitAsync(attempt, cancelToken))
                await events.RaiseAloneAsync(new AccountEvent(AccountEventKind.SignInBlocked, account.Id), cancelToken);
            throw wrongPassword();
        }

        await limits.SucceedAsync(attempt, cancelToken);
        if (isOutdated)
            await replaceHashAsync(account!, password, cancelToken);
        return account!;
    }

    /// <summary>Asks the signed-in person for the password again. A wrong one counts as a failed login.</summary>
    /// <exception cref="AppException">The password is wrong, the client has to wait, or the account has no password here.</exception>
    public async Task CheckOwnAsync(Guid accountId, string password, string? client, CancellationToken cancelToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, cancelToken)
            ?? throw errors.Create(AccountError.NotSignedIn, "Sign in first");
        if (account.PasswordHash == null)
            throw errors.Create(AccountError.NotAllowed, "This account has no password here");
        await CheckAsync(account.UserName, password, client);
    }

    private AppException wrongPassword() => errors.Create(AccountError.WrongPassword, "The user name or the password is not right");

    private async Task replaceHashAsync(Account account, string password, CancellationToken cancelToken)
    {
        var hash = Passwords.Hash(password);
        // Not when the password was changed in the meantime.
        await db.Accounts.Where(a => a.Id == account.Id && a.PasswordHash == account.PasswordHash)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.PasswordHash, hash), cancelToken);
    }
}
