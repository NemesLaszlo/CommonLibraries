using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts;

/// <summary>
/// Hears what happens to accounts, for example to keep an audit. Register it with <c>AddScoped</c>; several may listen, and none
/// is needed.
/// </summary>
public interface IAccountEvents
{
    /// <summary>
    /// Called for each event, before the change is final. Rows that the listener adds to the registered context are saved with the
    /// change or not at all, so it does not save them itself. When it throws, the change is taken back.
    /// <see cref="AccountEventKind.SignInBlocked"/> comes without a change: there, a listener that throws is only logged.
    /// </summary>
    Task OnAccountEventAsync(AccountEvent accountEvent, CancellationToken cancelToken);
}

/// <summary>Something that happened to an account. It has ids only: no name, email, password, token or address of a client.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="AccountId">The account it happened to.</param>
public sealed record AccountEvent(AccountEventKind Kind, Guid AccountId)
{
    /// <summary>
    /// The account that did it. Null when nobody was signed in: the command line, the settings, the directory, the code of the
    /// application, or a stranger.
    /// </summary>
    public Guid? ActorId { get; init; }

    /// <summary>The permissions that the account got, without what they include. A new account has its first ones here.</summary>
    public IReadOnlyList<string> PermissionsAdded { get; init; } = [];

    /// <summary>The permissions that the account lost.</summary>
    public IReadOnlyList<string> PermissionsRemoved { get; init; } = [];

    /// <summary>For <see cref="AccountEventKind.PermissionsChanged"/>: who gave or took them.</summary>
    public AccountPermissionSource? PermissionSource { get; init; }
}

/// <summary>What can happen to an account. One change is one event.</summary>
public enum AccountEventKind
{
    /// <summary>The account was created as the first administrator. There is no <see cref="Created"/> besides.</summary>
    FirstAdministrator,

    /// <summary>The account was created.</summary>
    Created,

    /// <summary>An administrator disabled the account.</summary>
    Disabled,

    /// <summary>An administrator enabled the account again.</summary>
    Enabled,

    /// <summary>The account is being deleted. Its row is still there, the rows of the application are gone.</summary>
    Deleted,

    /// <summary>The permissions changed.</summary>
    PermissionsChanged,

    /// <summary>An administrator made a link to a new password.</summary>
    PasswordResetByAdministrator,

    /// <summary>
    /// Somebody entered wrong passwords for this account until they had to wait. It comes once, with the last wrong password, and
    /// never for a name without an account.
    /// </summary>
    SignInBlocked,

    /// <summary>The command <c>accounts make-admin</c> made the account an administrator.</summary>
    MadeAdministrator
}

/// <summary>Tells the listeners.</summary>
internal sealed class AccountEventSender(IEnumerable<IAccountEvents> listeners, IAccountsDbContext db, ILogger<AccountEventSender> log)
{
    /// <summary>
    /// Call it in the transaction of the change, after its last write and before the last <c>SaveChangesAsync</c>. When that fails
    /// and the code goes on with the same context, it first calls <see cref="ContextExtensions.ForgetChanges"/> and then raises
    /// the events again.
    /// </summary>
    public async Task RaiseAsync(AccountEvent accountEvent, CancellationToken cancelToken)
    {
        foreach (var listener in listeners)
            await listener.OnAccountEventAsync(accountEvent, cancelToken);
    }

    /// <summary>
    /// For an event without a change. The caller of the request must get the same answer whatever the listeners do, so a failure is
    /// logged.
    /// </summary>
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
