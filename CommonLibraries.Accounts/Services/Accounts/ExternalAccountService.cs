using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login.DTOs;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class ExternalAccountService(IAccountsDbContext db, IAccountCreationService creation, IAccountEmailService emails)
    : IExternalAccountService
{
    private const int LongestEmail = 254;
    private const int LongestDisplayName = 256;

    public Task<Account?> FindAsync(ExternalIdentity identity, CancellationToken cancelToken)
    {
        var key = identity.Key;
        return db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => db.AccountLogins.Any(l => l.AccountId == a.Id && l.IdentityKey == key), cancelToken);
    }

    public async Task<Guid> CreateAsync(ExternalIdentity identity, NewAccount account, FirstAdministrator first, bool isEmailConfirmed,
        CancellationToken cancelToken)
    {
        var provenKey = isEmailConfirmed && account.Email != null ? ComparisonForm.Of(account.Email) : null;
        var claims = await emails.FindClaimsAsync(provenKey, Guid.Empty, cancelToken);
        try
        {
            return await creation.CreateAsync(account with { TakesFreeName = true }, first, async id =>
            {
                db.AccountLogins.Add(identity.LoginOf(id));
                await db.SaveChangesAsync(cancelToken);
                if (provenKey == null)
                    return;
                await db.LockAccountsAsync(id, claims, cancelToken);
                await emails.ReserveAsync(id, provenKey, claims, cancelToken);
            }, cancelToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            if (await FindAsync(identity, cancelToken) is { } other)
                return other.Id;
            throw;
        }
    }

    /// <summary>The address when the application can use it, otherwise null: others write it, so it can be anything.</summary>
    public static string? EmailOf(string? email) =>
        email?.Trim() is { Length: > 0 and <= LongestEmail } address && new PlainEmailAttribute().IsValid(address) ? address : null;

    /// <summary>The name to show, cut to what the column can hold.</summary>
    public static string? DisplayNameOf(string? name)
    {
        if (name == null || name.Length <= LongestDisplayName)
            return name;
        // Two parts can make one character, and half of it cannot be stored.
        return name[..(char.IsHighSurrogate(name[LongestDisplayName - 1]) ? LongestDisplayName - 1 : LongestDisplayName)];
    }
}
