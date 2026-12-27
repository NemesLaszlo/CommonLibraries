using System.Buffers.Text;
using System.Linq.Expressions;
using System.Security.Cryptography;
using CommonLibraries.Accounts.Database;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Users;

/// <summary>Makes and uses the tokens of links that work once. The database has only their hashes.</summary>
internal sealed class AccountTokens(IAccountsDbContext db, TimeProvider clock, IAccountErrors errors)
{
    /// <summary>Makes a token.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="purpose">What the token is for.</param>
    /// <param name="emailKey">The address it is sent to, in the comparison form; null for a link that an administrator hands over.</param>
    /// <param name="cancelToken">Cancels the work.</param>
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

    /// <summary>Uses a token up, in the transaction of what it allows. Of two requests at once only one gets it.</summary>
    /// <exception cref="AppException"><see cref="AccountError.InvalidToken"/>: the token does not work, or not any more.</exception>
    public async Task<AccountToken> UseAsync(string token, AccountTokenPurpose purpose, CancellationToken cancelToken)
    {
        var (hash, now) = (Sha256Hex.Of(token), clock.GetUtcNow().UtcDateTime);
        if (await db.AccountTokens.Where(t => t.Hash == hash && t.Purpose == purpose && t.Used == null && t.Ends > now)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.Used, now), cancelToken) == 0)
            throw errors.InvalidToken();
        return await db.AccountTokens.AsNoTracking().SingleAsync(t => t.Hash == hash, cancelToken);
    }

    /// <summary>Ends tokens that nobody has used.</summary>
    public Task EndAsync(Expression<Func<AccountToken, bool>> which, CancellationToken cancelToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.AccountTokens.Where(which).Where(t => t.Used == null).ExecuteUpdateAsync(set => set.SetProperty(t => t.Used, now), cancelToken);
    }

    // A new password opens the account, so its link lives shorter.
    private static TimeSpan durationOf(AccountTokenPurpose purpose) =>
        purpose == AccountTokenPurpose.ResetPassword ? TimeSpan.FromHours(1) : TimeSpan.FromDays(3);
}
