namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Accounts, for the code of the application.</summary>
public interface IAccountService
{
    /// <summary>
    /// Ends all sessions of an account. Other servers and open connections notice within <c>LoginSettings:SessionCheckInterval</c>, 30
    /// seconds by default. A command is such another server: what it ends can be used on a running one for that time. The same goes for
    /// code without a request, such as a job, when it calls this in a transaction of its own.
    /// </summary>
    Task EndAllSessionsAsync(Guid accountId, CancellationToken cancelToken = default);

    /// <summary>
    /// Deletes an account with everything that belongs to it, without asking anybody. It has a transaction of its own, so there must be
    /// none. In the event nobody is the actor. The same person can get a new account later; to keep somebody out, disable the account.
    /// </summary>
    /// <remarks>
    /// Requests and jobs that are on their way can still try to write rows of the account. One with a foreign key to it fails. One without
    /// is stored, so the application needs a job that deletes such rows. Servers and connections notice as with
    /// <see cref="EndAllSessionsAsync"/>; the server that deletes notices at once.
    /// </remarks>
    /// <exception cref="AppException">
    /// <see cref="AccountError.NotFound"/>, <see cref="AccountError.LastAdministrator"/>, or <see cref="AccountError.DeletionBusy"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The <see cref="IAccountDataEraser"/> has left rows of the account. Nothing was deleted.
    /// </exception>
    Task DeleteAsync(Guid accountId, CancellationToken cancelToken = default);
}
