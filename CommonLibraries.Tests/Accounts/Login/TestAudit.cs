using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Tests.Infrastructure;

namespace CommonLibraries.Tests.Accounts.Login;

/// <summary>Writes each event into a row of the application. It does not save it, as the interface says.</summary>
public class TestAudit(AccountsTestDbContext db, BrokenAudit broken) : IAccountEvents
{
    public Task OnAccountEventAsync(AccountEvent accountEvent, CancellationToken cancelToken)
    {
        if (accountEvent.Kind == broken.Kind)
            throw new IOException("The audit is full.");
        var actor = accountEvent.ActorId == null ? "nobody" : accountEvent.ActorId == accountEvent.AccountId ? "self" : "other";
        db.Members.Add(new Member { AccountId = accountEvent.AccountId, City = $"{accountEvent.Kind} {actor} [{string.Join(',', accountEvent.PermissionsAdded)}]" });
        return Task.CompletedTask;
    }
}
