using CommonLibraries.Accounts.Database;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Tells the listeners.</summary>
internal interface IAccountEventService
{
    /// <summary>
    /// Call it in the transaction of the change, after its last write and before the last <c>SaveChangesAsync</c>. When that fails
    /// and the code goes on with the same context, it first calls <see cref="ContextExtensions.ForgetChanges"/> and then raises
    /// the events again.
    /// </summary>
    Task RaiseAsync(AccountEvent accountEvent, CancellationToken cancelToken);

    /// <summary>
    /// For an event without a change. The caller of the request must get the same answer whatever the listeners do, so a failure is
    /// logged.
    /// </summary>
    Task RaiseAloneAsync(AccountEvent accountEvent, CancellationToken cancelToken);
}
