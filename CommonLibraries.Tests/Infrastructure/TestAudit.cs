using CommonLibraries.Accounts.Services.Accounts;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Writes each event into a row of the application. It does not save it, as the interface says.</summary>
public class TestAudit(AccountsTestDbContext db, BrokenAudit broken) : IAccountEvents
{
    public Task OnAccountEventAsync(AccountEvent accountEvent, CancellationToken cancelToken)
    {
        if (accountEvent.Kind == broken.Kind)
            throw new IOException("The audit is full.");
        var actor = accountEvent.ActorId == null ? "nobody" : accountEvent.ActorId == accountEvent.AccountId ? "self" : "other";
        var removed = accountEvent.PermissionsRemoved.Count == 0 ? "" : $" -[{string.Join(',', accountEvent.PermissionsRemoved)}]";
        db.Members.Add(new Member
        {
            AccountId = accountEvent.AccountId,
            City = $"{accountEvent.Kind} {actor} [{string.Join(',', accountEvent.PermissionsAdded)}]{removed}"
        });
        return Task.CompletedTask;
    }
}
