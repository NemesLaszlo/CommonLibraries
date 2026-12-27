using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Sessions;
using CommonLibraries.Accounts.Users;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Login.Local;

/// <summary>Sets new passwords.</summary>
internal sealed class LocalPasswords(IAccountsDbContext db, AccountTokens tokens, AccountEmails emails, AccountSessions sessions,
    AttemptLimits limits, IAccountErrors errors)
{
    /// <summary>Sets a password that the signed-in person chose. All sessions end, and links to a new password too.</summary>
    public async Task ChangeAsync(Guid accountId, string password, CancellationToken cancelToken)
    {
        var hash = Passwords.Hash(password);
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await setAsync(accountId, hash, cancelToken);
        await transaction.CommitAsync(cancelToken);
    }

    /// <summary>
    /// Sets a password with the token of a link. All sessions end. When the link is the first proof that the mailbox belongs to
    /// this person, it also confirms the address and removes linked logins: a stranger may have made the account with this address
    /// and linked a login of their own.
    /// </summary>
    /// <exception cref="AppException"><see cref="AccountError.InvalidToken"/>: the link does not work any more.</exception>
    public async Task ResetAsync(string token, string password, string? client, CancellationToken cancelToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        // First the token: a hash takes time, and strangers should not be able to ask for one.
        var used = await tokens.UseAsync(token, AccountTokenPurpose.ResetPassword, cancelToken);
        var account = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == used.AccountId, cancelToken);
        // A link that an administrator made was sent to no address.
        if (account.Source != AccountSource.Local || (used.EmailKey != null && used.EmailKey != account.EmailKey))
            throw errors.InvalidToken();
        await setAsync(account.Id, Passwords.Hash(password), cancelToken);
        if (used.EmailKey != null && account.ReservedEmailKey == null && !await emails.IsTakenAsync(used.EmailKey, account.Id, cancelToken)
            && await emails.ReserveAsync(account.Id, used.EmailKey, cancelToken))
            await db.AccountLogins.Where(l => l.AccountId == account.Id).ExecuteDeleteAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
        // Whoever forgot the password has often tried some before, and would have to wait now.
        await limits.ForgetAsync(AccountAttemptKind.LocalLogin, account.UserNameKey, client, cancelToken);
    }

    private async Task setAsync(Guid accountId, string hash, CancellationToken cancelToken)
    {
        await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.PasswordHash, hash), cancelToken);
        await tokens.EndAsync(t => t.AccountId == accountId && t.Purpose == AccountTokenPurpose.ResetPassword, cancelToken);
        await sessions.EndAllAsync(accountId, cancelToken);
    }
}
