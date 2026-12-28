using System.Security.Claims;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Login;

internal sealed class OwnerCheckService(IAccountsDbContext db, IPasswordCheckService passwords, IAccountErrors errors, TimeProvider clock)
    : IOwnerCheckService
{
    private static readonly TimeSpan recent = TimeSpan.FromMinutes(5);

    public async Task CheckAsync(ClaimsPrincipal user, string? password, string? client, CancellationToken cancelToken)
    {
        var accountId = SignedInUser.AccountOf(user)!.Value;
        if (await db.Accounts.AnyAsync(a => a.Id == accountId && a.PasswordHash != null, cancelToken))
        {
            await passwords.CheckOwnAsync(accountId, password ?? "", client, cancelToken);
            return;
        }
        var session = SignedInUser.SessionOf(user);
        var since = clock.GetUtcNow().UtcDateTime - recent;
        if (!await db.AccountSessions.AnyAsync(s => s.Id == session && s.Created > since, cancelToken))
            throw errors.Create(AccountError.SignInAgain, "Sign in again first, because this account has no password here");
    }
}
