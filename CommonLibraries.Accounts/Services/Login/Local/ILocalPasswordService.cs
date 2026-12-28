using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login.Local;

/// <summary>Sets new passwords.</summary>
internal interface ILocalPasswordService
{
    /// <summary>
    /// Sets a password that the signed-in person chose. All sessions end, and links to a new password too; the browser of the request gets
    /// a new session.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="accountId">The account.</param>
    /// <param name="verifiedHash">What <see cref="IPasswordCheckService.CheckOwnAsync"/> returned for the old password.</param>
    /// <param name="password">The new password.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <exception cref="AppException">Those of <see cref="IPasswordCheckService.LockAsync"/>.</exception>
    Task ChangeAsync(HttpContext context, Guid accountId, string verifiedHash, string password, CancellationToken cancelToken);

    /// <summary>
    /// Sets a password with the token of a link. All sessions end. When the link is the first proof that the mailbox belongs to
    /// this person, it also confirms the address and removes linked logins: a stranger may have made the account with this address
    /// and linked a login of their own.
    /// </summary>
    /// <exception cref="AppException"><see cref="AccountError.InvalidToken"/>: the link does not work any more.</exception>
    Task ResetAsync(string token, string password, string? client, CancellationToken cancelToken);
}
