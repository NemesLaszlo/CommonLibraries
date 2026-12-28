using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Login.Local;

internal sealed class LocalPasswordService(IAccountsDbContext db, IAccountTokenService tokens, IAccountEmailService emails,
    ISessionService sessions, IAttemptLimitService limits, IAccountErrors errors) : ILocalPasswordService
{
    public async Task ChangeAsync(Guid accountId, string password, CancellationToken cancelToken)
    {
        var hash = Passwords.Hash(password);
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await setAsync(accountId, hash, cancelToken);
        await transaction.CommitAsync(cancelToken);
    }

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
