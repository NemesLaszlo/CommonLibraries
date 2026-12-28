using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountEmailService(IAccountsDbContext db, IAccountTokenService tokens, IPasswordCheckService check, IAccountErrors errors)
    : IAccountEmailService
{
    public async Task ConfirmAsync(string token, CancellationToken cancelToken)
    {
        var found = await tokens.FindAsync(token, AccountTokenPurpose.ConfirmEmail, cancelToken);
        var claims = await FindClaimsAsync(found.EmailKey, found.AccountId, cancelToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await db.LockAccountsAsync(found.AccountId, claims, cancelToken);

        var used = await tokens.UseAsync(token, AccountTokenPurpose.ConfirmEmail, cancelToken);
        if (await IsTakenAsync(used.EmailKey!, used.AccountId, cancelToken))
            throw taken();
        if (!await ReserveAsync(used.AccountId, used.EmailKey!, claims, cancelToken))
            throw errors.InvalidToken();

        await transaction.CommitAsync(cancelToken);
    }

    public async Task<bool> ChangeOwnAsync(Guid accountId, string verifiedHash, string email, CancellationToken cancelToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        await check.LockAsync(accountId, verifiedHash, cancelToken);
        var isNew = await changeAsync(accountId, email, cancelToken);
        await transaction.CommitAsync(cancelToken);
        return isNew;
    }

    public async Task<Guid?> SetProvenAsync(Guid accountId, string? email, CancellationToken cancelToken)
    {
        var owner = await ownerOfAsync(email, accountId, cancelToken);
        try
        {
            await storeProvenAsync(accountId, owner == null ? email : null, cancelToken);
            return owner;
        }
        catch (Exception ex) when (ex.IsUniqueViolation())
        {
            // Another account confirmed it at this moment. The next round sees that.
            return await SetProvenAsync(accountId, email, cancelToken);
        }
    }

    public Task<bool> IsTakenAsync(string emailKey, Guid accountId, CancellationToken cancelToken) =>
        db.Accounts.AnyAsync(a => a.ReservedEmailKey == emailKey && a.Id != accountId, cancelToken);

    public async Task<IReadOnlyList<Guid>> FindClaimsAsync(string? emailKey, Guid accountId, CancellationToken cancelToken)
    {
        if (emailKey == null)
            return [];
        return await db.Accounts.Where(a => a.EmailKey == emailKey && a.Id != accountId && a.ReservedEmailKey == null).Select(a => a.Id)
            .ToListAsync(cancelToken);
    }

    public async Task<bool> ReserveAsync(Guid accountId, string emailKey, IReadOnlyList<Guid> claims, CancellationToken cancelToken)
    {
        try
        {
            var changed = await db.Accounts.Where(a => a.Id == accountId && a.EmailKey == emailKey)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.ReservedEmailKey, emailKey), cancelToken);
            if (changed == 0)
                return false;
        }
        catch (Exception ex) when (ex.IsUniqueViolation())
        {
            // Another account confirmed it at this moment.
            throw taken();
        }

        await removeClaimsAsync(claims, emailKey, cancelToken);
        return true;
    }

    private async Task<Guid?> ownerOfAsync(string? email, Guid accountId, CancellationToken cancelToken)
    {
        if (email == null)
            return null;
        var key = ComparisonForm.Of(email);
        return await db.Accounts.Where(a => a.ReservedEmailKey == key && a.Id != accountId).Select(a => (Guid?)a.Id)
            .SingleOrDefaultAsync(cancelToken);
    }

    private async Task storeProvenAsync(Guid accountId, string? email, CancellationToken cancelToken)
    {
        var key = email == null ? null : ComparisonForm.Of(email);
        var stored = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, cancelToken);
        if (stored == null)
            return;
        // Mostly nothing has changed, and then nobody has to wait.
        if (stored.Email == email && stored.EmailKey == key && stored.ReservedEmailKey == key)
            return;
        var claims = await FindClaimsAsync(key, accountId, cancelToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        // It can be deleted by now. Then the others may keep the address.
        if (await db.LockAccountsAsync(accountId, claims, cancelToken) == null)
            return;

        await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.Email, email)
            .SetProperty(a => a.EmailKey, key).SetProperty(a => a.ReservedEmailKey, key), cancelToken);
        if (key != null)
            await removeClaimsAsync(claims, key, cancelToken);
        await transaction.CommitAsync(cancelToken);
    }

    private async Task removeClaimsAsync(IReadOnlyList<Guid> claims, string emailKey, CancellationToken cancelToken)
    {
        foreach (var id in claims)
        {
            // Found by the id, because MySQL would also lock the entries of an index that it searches for the address, and others wait for
            // these. The account can have another address by now, and keeps that one.
            await db.Accounts.Where(a => a.Id == id && a.EmailKey == emailKey && a.ReservedEmailKey == null).ExecuteUpdateAsync(set =>
                set.SetProperty(a => a.Email, (string?)null).SetProperty(a => a.EmailKey, (string?)null), cancelToken);
            await tokens.EndAsync(t => t.AccountId == id && t.EmailKey == emailKey, cancelToken);
        }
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
