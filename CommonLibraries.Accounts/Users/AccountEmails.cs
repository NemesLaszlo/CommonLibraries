using CommonLibraries.Accounts.Database;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Users;

/// <summary>
/// The email addresses of accounts. Several accounts can have the same address until one of them proves it; from then on it is
/// reserved for this one.
/// </summary>
internal sealed class AccountEmails(IAccountsDbContext db, AccountTokens tokens, IAccountErrors errors)
{
    /// <summary>Confirms the address that the token was sent to, when it is still that of the account.</summary>
    /// <exception cref="AppException">The link does not work any more, or another account has confirmed the address.</exception>
    public async Task ConfirmAsync(string token, CancellationToken cancelToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        var used = await tokens.UseAsync(token, AccountTokenPurpose.ConfirmEmail, cancelToken);
        if (await IsTakenAsync(used.EmailKey!, used.AccountId, cancelToken))
            throw taken();
        if (!await ReserveAsync(used.AccountId, used.EmailKey!, cancelToken))
            throw errors.InvalidToken();
        await transaction.CommitAsync(cancelToken);
    }

    /// <summary>Gives an account another address, which is not confirmed. Links that were sent to the old one end.</summary>
    /// <returns>False when it is the same address, perhaps with other capital letters. Then it stays as confirmed as it was.</returns>
    public async Task<bool> ChangeAsync(Guid accountId, string email, CancellationToken cancelToken)
    {
        var key = ComparisonForm.Of(email);
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        var isSame = await db.Accounts.Where(a => a.Id == accountId && a.EmailKey == key)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Email, email), cancelToken) > 0;
        if (!isSame)
        {
            await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.Email, email)
                .SetProperty(a => a.EmailKey, key).SetProperty(a => a.ReservedEmailKey, (string?)null), cancelToken);
            await tokens.EndAsync(t => t.AccountId == accountId, cancelToken);
        }
        await transaction.CommitAsync(cancelToken);
        return !isSame;
    }

    /// <summary>True when another account has confirmed the address.</summary>
    public Task<bool> IsTakenAsync(string emailKey, Guid accountId, CancellationToken cancelToken) =>
        db.Accounts.AnyAsync(a => a.ReservedEmailKey == emailKey && a.Id != accountId, cancelToken);

    /// <summary>
    /// Reserves an address for the account that has proved it, in the transaction of the caller. Accounts that only claimed it lose
    /// it. False when it is not the address of the account any more.
    /// </summary>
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

    private AppException taken() => errors.Create(AccountError.EmailTaken, "This email address belongs to another account");
}
