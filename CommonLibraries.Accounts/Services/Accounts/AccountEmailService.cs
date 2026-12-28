using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountEmailService(IAccountsDbContext db, IAccountTokenService tokens, IPasswordCheckService check, IAccountErrors errors)
    : IAccountEmailService
{
    public async Task ConfirmAsync(string token, CancellationToken cancelToken)
    {
        var accountId = await tokens.AccountOfAsync(token, AccountTokenPurpose.ConfirmEmail, cancelToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await db.LockAccountAsync(accountId, cancelToken);
        var used = await tokens.UseAsync(token, AccountTokenPurpose.ConfirmEmail, cancelToken);
        if (await IsTakenAsync(used.EmailKey!, used.AccountId, cancelToken))
            throw taken();
        if (!await ReserveAsync(used.AccountId, used.EmailKey!, cancelToken))
            throw errors.InvalidToken();
        await transaction.CommitAsync(cancelToken);
    }

    public async Task<bool> ChangeAsync(Guid accountId, string email, CancellationToken cancelToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        var isNew = await changeAsync(accountId, email, cancelToken);
        await transaction.CommitAsync(cancelToken);
        return isNew;
    }

    public async Task<bool> ChangeOwnAsync(Guid accountId, string verifiedHash, string email, CancellationToken cancelToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await check.LockAsync(accountId, verifiedHash, cancelToken);
        var isNew = await changeAsync(accountId, email, cancelToken);
        await transaction.CommitAsync(cancelToken);
        return isNew;
    }

    public Task<bool> IsTakenAsync(string emailKey, Guid accountId, CancellationToken cancelToken) =>
        db.Accounts.AnyAsync(a => a.ReservedEmailKey == emailKey && a.Id != accountId, cancelToken);

    public async Task<bool> ReserveAsync(Guid accountId, string emailKey, CancellationToken cancelToken)
    {
        try
        {
            if (await db.Accounts.Where(a => a.Id == accountId && a.EmailKey == emailKey)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.ReservedEmailKey, emailKey), cancelToken) == 0)
                return false;
        }
        catch (Exception ex) when (ex.IsUniqueViolation())
        {
            // Another account confirmed it at this moment.
            throw taken();
        }
        await tokens.EndAsync(t => t.EmailKey == emailKey && t.AccountId != accountId, cancelToken);
        await db.Accounts.Where(a => a.EmailKey == emailKey && a.Id != accountId).ExecuteUpdateAsync(set =>
            set.SetProperty(a => a.Email, (string?)null).SetProperty(a => a.EmailKey, (string?)null), cancelToken);
        return true;
    }

    private async Task<bool> changeAsync(Guid accountId, string email, CancellationToken cancelToken)
    {
        var key = ComparisonForm.Of(email);
        var isSame = await db.Accounts.Where(a => a.Id == accountId && a.EmailKey == key)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Email, email), cancelToken) > 0;
        if (!isSame)
        {
            await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.Email, email)
                .SetProperty(a => a.EmailKey, key).SetProperty(a => a.ReservedEmailKey, (string?)null), cancelToken);
            await tokens.EndAsync(t => t.AccountId == accountId, cancelToken);
        }
        return !isSame;
    }

    private AppException taken() => errors.Create(AccountError.EmailTaken, "This email address belongs to another account");
}
