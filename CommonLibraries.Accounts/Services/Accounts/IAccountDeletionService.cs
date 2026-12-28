using System.Security.Claims;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>
/// Deletes accounts, with everything of them in the library and the application, in one transaction. The user name and the email address
/// are free again afterwards: all rows refer to the id and none to a name, and to keep the name would be to keep something of the person.
/// </summary>
/// <remarks>
/// Both throw an <see cref="AppException"/>: <see cref="AccountError.LastAdministrator"/>, or <see cref="AccountError.DeletionBusy"/>
/// after several tries. An <see cref="InvalidOperationException"/> says that the application has left rows of the account. Nothing is
/// deleted then.
/// </remarks>
internal interface IAccountDeletionService
{
    /// <summary>Deletes the account of the signed-in user, when the session is still open at that moment: a new password ends it.</summary>
    /// <param name="user">The signed-in user. <see cref="Login.IOwnerCheckService"/> has asked for the password.</param>
    /// <param name="cancelToken">Cancels the work, until the account is gone.</param>
    /// <exception cref="AppException"><see cref="AccountError.NotSignedIn"/>: the session or the account has ended.</exception>
    Task DeleteOwnAsync(ClaimsPrincipal user, CancellationToken cancelToken);

    /// <summary>Deletes an account.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="actorId">Who does it, for the event; null for the code of the application.</param>
    /// <param name="check">Throws when it is not allowed. The account and the administrators are locked then.</param>
    /// <param name="cancelToken">Cancels the work, until the account is gone.</param>
    /// <exception cref="AppException"><see cref="AccountError.NotFound"/>: there is no such account.</exception>
    Task DeleteAsync(Guid accountId, Guid? actorId, Func<Task>? check, CancellationToken cancelToken);
}
