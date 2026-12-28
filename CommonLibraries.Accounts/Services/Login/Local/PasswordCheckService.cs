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
