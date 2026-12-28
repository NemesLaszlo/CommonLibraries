using CommonLibraries.Accounts.Services.Accounts;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Writes each event into a row that stays when the account goes.</summary>
public class LastingAudit(AccountsTestDbContext db, BrokenAudit broken) : IAccountEvents
{
    public Task OnAccountEventAsync(AccountEvent accountEvent, CancellationToken cancelToken)
    {
        if (accountEvent.Kind == broken.Kind)
            throw new IOException("The audit is full.");
        var actor = accountEvent.ActorId == null ? "nobody" : accountEvent.ActorId == accountEvent.AccountId ? "self" : "other";
        db.AuditLines.Add(new AuditLine
        {
            AccountId = accountEvent.AccountId,
            Text = $"{accountEvent.Kind} {actor} [{string.Join(',', accountEvent.PermissionsAdded)}]"
        });
        return Task.CompletedTask;
    }
}
