using CommonLibraries.Accounts.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Accounts.Services.Login.Directory;

internal sealed class DirectoryUpdateService(IAccountsDbContext db, IGivenPermissionService permissions, IAccountEmailService emails,
    TakenAddresses taken, TimeProvider clock) : IDirectoryUpdateService
{
    public async Task UpdateAsync(Guid accountId, DirectoryUser user, CancellationToken cancelToken)
    {
        await permissions.UpdateAsync(accountId, user.Permissions, cancelToken);
        await updateAddressAsync(accountId, user.Email, cancelToken);

        var now = clock.GetUtcNow().UtcDateTime;
        await db.Accounts.Where(a => a.Id == accountId).ExecuteUpdateAsync(set => set.SetProperty(a => a.LastDirectoryCheck, now), cancelToken);
    }

    public Task RemoveAddressAsync(Guid accountId, CancellationToken cancelToken) => emails.SetProvenAsync(accountId, null, cancelToken);

    private async Task updateAddressAsync(Guid accountId, string? written, CancellationToken cancelToken)
    {
        // Something is there that nobody can use. It does not say that the person has no address any more.
        var email = ExternalAccountService.EmailOf(written);
        if (email == null && !string.IsNullOrWhiteSpace(written))
            return;

        var owner = await emails.SetProvenAsync(accountId, email, cancelToken);
        if (owner != null)
            taken.Log(accountId, owner.Value);
    }
}
