using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class SignedInUserService(IAccountsDbContext db, ISessionService sessions, HeldPermissions permissions,
    IAccountErrors errors, IOwnFields? fields = null) : ISignedInUserService
{
    public async Task<SignedInUserDTO> SignInAsync(HttpContext context, Guid accountId, CancellationToken cancelToken)
    {
        await sessions.SignInAsync(context, accountId);
        return await ReadAsync(accountId, cancelToken);
    }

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
