using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Login.Local;

internal sealed class LocalPasswordService(IAccountsDbContext db, IPasswordCheckService check, IAccountTokenService tokens,
    IAccountEmailService emails, IAccountEventService events, ISessionService sessions, IAttemptLimitService limits, IAccountErrors errors)
    : ILocalPasswordService
{
    public async Task ChangeAsync(HttpContext context, Guid accountId, string verifiedHash, string password, CancellationToken cancelToken)
    {
        var hash = Passwords.Hash(password);
        // The request keeps the answer. In the transaction, another connection would look for the session, and wait for this one.
        await context.AuthenticateAsync(SignedInUser.Scheme);
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await check.LockAsync(accountId, verifiedHash, cancelToken);
        await setAsync(accountId, hash, cancelToken);
        // Not after the commit: a reset that comes then ends all sessions, and this one would begin after it.
        await sessions.SignInAsync(context, accountId);
        await transaction.CommitAsync(cancelToken);
    }

    public async Task ResetAsync(string token, string password, string? client, CancellationToken cancelToken)
    {
        // First the token: a hash takes time, and strangers should not be able to ask for one.
        var found = await tokens.FindAsync(token, AccountTokenPurpose.ResetPassword, cancelToken);
        var claims = await emails.FindClaimsAsync(found.EmailKey, found.AccountId, cancelToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        var account = await db.LockAccountsAsync(found.AccountId, claims, cancelToken) ?? throw errors.InvalidToken();
        var used = await tokens.UseAsync(token, AccountTokenPurpose.ResetPassword, cancelToken);
        // A link that an administrator made was sent to no address.
        if (account.Source != AccountSource.Local || (used.EmailKey != null && used.EmailKey != account.EmailKey))
            throw errors.InvalidToken();
        await setAsync(account.Id, Passwords.Hash(password), cancelToken);
        if (used.EmailKey != null && account.ReservedEmailKey == null && !await emails.IsTakenAsync(used.EmailKey, account.Id, cancelToken)
            && await emails.ReserveAsync(account.Id, used.EmailKey, claims, cancelToken))
            await removeLoginsAsync(account.Id, cancelToken);
        await transaction.CommitAsync(cancelToken);
        // Whoever forgot the password has often tried some before, and would have to wait now.
        await limits.ForgetAsync(AccountAttemptKind.LocalLogin, account.UserNameKey, client, cancelToken);
    }

    private async Task removeLoginsAsync(Guid accountId, CancellationToken cancelToken)
    {
        var logins = db.AccountLogins.Where(l => l.AccountId == accountId);
        var providers = await logins.Select(l => l.Provider).ToArrayAsync(cancelToken);
        await logins.ExecuteDeleteAsync(cancelToken);
        foreach (var provider in providers)
            await events.RaiseAsync(new AccountEvent(AccountEventKind.LoginUnlinked, accountId) { Provider = provider }, cancelToken);
        await db.SaveChangesAsync(cancelToken);
    }

    private async Task setAsync(Guid accountId, string hash, CancellationToken cancelToken)
    {
        await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.PasswordHash, hash), cancelToken);
        await tokens.EndAsync(t => t.AccountId == accountId && t.Purpose == AccountTokenPurpose.ResetPassword, cancelToken);
        await sessions.EndAllAsync(accountId, cancelToken);
    }
}
