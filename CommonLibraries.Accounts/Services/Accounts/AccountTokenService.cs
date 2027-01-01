using System.Buffers.Text;
using System.Linq.Expressions;
using System.Security.Cryptography;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountTokenService(IAccountsDbContext db, TimeProvider clock, IAccountErrors errors) : IAccountTokenService
{
    public async Task<string> CreateAsync(Guid accountId, AccountTokenPurpose purpose, string? emailKey, CancellationToken cancelToken)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        db.AccountTokens.Add(new AccountToken
        {
            Hash = Sha256Hex.Of(token),
            Purpose = purpose,
            AccountId = accountId,
            EmailKey = emailKey,
            Ends = clock.GetUtcNow().UtcDateTime + durationOf(purpose)
        });
        await db.SaveChangesAsync(cancelToken);
        return token;
    }

    public async Task<AccountToken> FindAsync(string token, AccountTokenPurpose purpose, CancellationToken cancelToken) =>
        await working(Sha256Hex.Of(token), purpose, clock.GetUtcNow().UtcDateTime).AsNoTracking().SingleOrDefaultAsync(cancelToken)
            ?? throw errors.InvalidToken();

    public async Task<AccountToken> UseAsync(string token, AccountTokenPurpose purpose, CancellationToken cancelToken)
    {
        var (hash, now) = (Sha256Hex.Of(token), clock.GetUtcNow().UtcDateTime);
        if (await working(hash, purpose, now).ExecuteUpdateAsync(set => set.SetProperty(t => t.Used, now), cancelToken) == 0)
            throw errors.InvalidToken();
        return await db.AccountTokens.AsNoTracking().SingleAsync(t => t.Hash == hash, cancelToken);
    }

    public Task EndHandedOverAsync(Guid accountId, CancellationToken cancelToken) =>
        EndAsync(t => t.AccountId == accountId && t.Purpose == AccountTokenPurpose.ResetPassword && t.EmailKey == null, cancelToken);

    public Task EndAsync(Expression<Func<AccountToken, bool>> which, CancellationToken cancelToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.AccountTokens.Where(which).Where(t => t.Used == null).ExecuteUpdateAsync(set => set.SetProperty(t => t.Used, now), cancelToken);
    }

    private IQueryable<AccountToken> working(string hash, AccountTokenPurpose purpose, DateTime now) =>
        db.AccountTokens.Where(t => t.Hash == hash && t.Purpose == purpose && t.Used == null && t.Ends > now);

    // A new password opens the account, so its link lives shorter.
    private static TimeSpan durationOf(AccountTokenPurpose purpose) =>
        purpose == AccountTokenPurpose.ResetPassword ? TimeSpan.FromHours(1) : TimeSpan.FromDays(3);
}
