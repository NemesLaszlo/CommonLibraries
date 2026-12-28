using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Requests;
using CommonLibraries.Accounts.Sessions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Endpoints;

/// <summary>Reads the signed-in user for the answers of the endpoints.</summary>
internal sealed class SignedInUserReader(IAccountsDbContext db, AccountSessions sessions, HeldPermissions permissions,
    IAccountErrors errors, IOwnFields? fields = null)
{
    /// <summary>Signs an account in, and returns it.</summary>
    public async Task<SignedInUserDTO> SignInAsync(HttpContext context, Guid accountId, CancellationToken cancelToken)
    {
        await sessions.SignInAsync(context, accountId);
        return await ReadAsync(accountId, cancelToken);
    }

    /// <summary>Reads an account.</summary>
    /// <exception cref="AppException">It was deleted on another server, and this one has not noticed yet.</exception>
    public async Task<SignedInUserDTO> ReadAsync(Guid accountId, CancellationToken cancelToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accountId, cancelToken)
            ?? throw errors.Create(AccountError.NotSignedIn, "Sign in first");
        var stored = await db.AccountPermissions.Where(p => p.AccountId == accountId).Select(p => p.Permission).ToArrayAsync(cancelToken);
        return new SignedInUserDTO
        {
            Id = account.Id,
            UserName = account.UserName,
            DisplayName = account.DisplayName,
            Email = account.Email,
            EmailConfirmed = account.ReservedEmailKey != null,
            Permissions = permissions.Of(stored),
            ProfileComplete = fields == null || await fields.AreCompleteAsync(accountId, cancelToken)
        };
    }
}
