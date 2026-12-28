using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Administration.Models.Audit;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Administration.Services.Audit;

/// <summary>Writes an entry for everything that happens to an account. The accounts save it with the change.</summary>
internal sealed class AccountAudit(IAuditService audit, IAdministrationDbContext db, TimeProvider clock) : IAccountEvents
{
    public async Task OnAccountEventAsync(AccountEvent accountEvent, CancellationToken cancelToken)
    {
        if (accountEvent.Kind == AccountEventKind.SignInBlocked && await isBlockedAlreadyAsync(accountEvent.AccountId, cancelToken))
            return;
        var kind = kindOf(accountEvent.Kind);
        var changes = changesOf(accountEvent);
        if (kind == AdministrationAuditKind.AccountChanged)
            changes.Insert(0, new AuditChange("Event", null, accountEvent.Kind));
        // Never the user of the request: at a sign-in, that can be somebody else than the one who is just coming.
        audit.Add(kind, accountEvent.AccountId, changes: changes,
            actor: accountEvent.ActorId is { } actor ? AuditActor.Account(actor) : AuditActor.Nobody);
    }

    /// <summary>
    /// A kind without a line here still gets an entry: an error would undo the change of the account. A test fails until it has its line.
    /// </summary>
    private static AdministrationAuditKind kindOf(AccountEventKind kind) => kind switch
    {
        AccountEventKind.FirstAdministrator => AdministrationAuditKind.AccountFirstAdministrator,
        AccountEventKind.Created => AdministrationAuditKind.AccountCreated,
        AccountEventKind.Disabled => AdministrationAuditKind.AccountDisabled,
        AccountEventKind.Enabled => AdministrationAuditKind.AccountEnabled,
        AccountEventKind.Deleted => AdministrationAuditKind.AccountDeleted,
        AccountEventKind.PermissionsChanged => AdministrationAuditKind.AccountPermissionsChanged,
        AccountEventKind.PasswordResetByAdministrator => AdministrationAuditKind.AccountPasswordResetByAdministrator,
        AccountEventKind.SignInBlocked => AdministrationAuditKind.AccountSignInBlocked,
        AccountEventKind.MadeAdministrator => AdministrationAuditKind.AccountMadeAdministrator,
        AccountEventKind.LoginLinked => AdministrationAuditKind.AccountLoginLinked,
        AccountEventKind.LoginUnlinked => AdministrationAuditKind.AccountLoginUnlinked,
        _ => AdministrationAuditKind.AccountChanged
    };

    /// <summary>
    /// Somebody who guesses passwords all day would fill the audit otherwise. Two servers that ask at the same moment can write two
    /// entries, which does no harm.
    /// </summary>
    private Task<bool> isBlockedAlreadyAsync(Guid accountId, CancellationToken cancelToken)
    {
        var yesterday = clock.GetUtcNow().UtcDateTime.AddDays(-1);
        return db.AuditEntries.AnyAsync(e => e.AccountId == accountId && e.At > yesterday
            && e.Kind == nameof(AdministrationAuditKind.AccountSignInBlocked), cancelToken);
    }

    private static List<AuditChange> changesOf(AccountEvent accountEvent)
    {
        List<AuditChange> changes =
        [
            .. listsOf(accountEvent.PermissionsAdded).Select(list => new AuditChange(nameof(accountEvent.PermissionsAdded), null, list)),
            .. listsOf(accountEvent.PermissionsRemoved).Select(list => new AuditChange(nameof(accountEvent.PermissionsRemoved), list, null))
        ];
        if (accountEvent.PermissionSource is { } source)
            changes.Add(new AuditChange(nameof(accountEvent.PermissionSource), null, source));
        if (accountEvent.Provider is { } provider)
            changes.Add(accountEvent.Kind == AccountEventKind.LoginUnlinked
                ? new AuditChange(nameof(accountEvent.Provider), provider, null)
                : new AuditChange(nameof(accountEvent.Provider), null, provider));
        return changes;
    }

    /// <summary>
    /// The names as a text, such as <c>AuditReader, StatusReader</c>. Several texts when one would be cut, because no permission may be
    /// missing here.
    /// </summary>
    private static List<string> listsOf(IEnumerable<string> permissions)
    {
        var lists = new List<string>();
        foreach (var permission in permissions)
            if (lists.Count > 0 && $"{lists[^1]}, {permission}" is { Length: <= AuditChanges.MaxValueLength } longer)
                lists[^1] = longer;
            else
                lists.Add(permission);
        return lists;
    }
}
