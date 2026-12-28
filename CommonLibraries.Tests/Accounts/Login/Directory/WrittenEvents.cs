using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Tests.Infrastructure;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>Writes each event into a row of the application, with everything that it says.</summary>
public class WrittenEvents(AccountsTestDbContext db, BrokenAudit broken) : IAccountEvents
{
    public Task OnAccountEventAsync(AccountEvent accountEvent, CancellationToken cancelToken)
    {
        if (accountEvent.Kind == broken.Kind)
            throw new IOException("The audit is full.");
        var actor = accountEvent.ActorId == null ? "nobody" : "self";
        var changes = accountEvent.PermissionsAdded.Select(p => $" +{p}").Concat(accountEvent.PermissionsRemoved.Select(p => $" -{p}"));
        var source = accountEvent.PermissionSource == null ? "" : $" by {accountEvent.PermissionSource}";
        var provider = accountEvent.Provider == null ? "" : $" at {accountEvent.Provider}";
        db.Members.Add(new Member { AccountId = accountEvent.AccountId, City = $"{accountEvent.Kind} {actor}{string.Concat(changes)}{source}{provider}" });
        return Task.CompletedTask;
    }
}
