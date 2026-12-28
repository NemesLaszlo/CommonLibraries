using CommonLibraries.Accounts.Database;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountEventService(IEnumerable<IAccountEvents> listeners, IAccountsDbContext db, ILogger<AccountEventService> log)
    : IAccountEventService
{
    public async Task RaiseAsync(AccountEvent accountEvent, CancellationToken cancelToken)
    {
        foreach (var listener in listeners)
            await listener.OnAccountEventAsync(accountEvent, cancelToken);
    }

    public async Task RaiseAloneAsync(AccountEvent accountEvent, CancellationToken cancelToken)
    {
        try
        {
            await RaiseAsync(accountEvent, cancelToken);
            await db.SaveChangesAsync(cancelToken);
        }
        catch (Exception ex)
        {
            db.ForgetChanges();
            log.LogWarning(ex, "The event {Kind} of account {Account} was not recorded, so it is missing in what listens to the accounts, " +
                "such as an audit. The request itself went on. Check that the database can be reached", accountEvent.Kind, accountEvent.AccountId);
        }
    }
}
