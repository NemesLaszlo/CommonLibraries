using System.Security.Claims;
using CommonLibraries.Accounts.Services.Accounts;

namespace CommonLibraries.Accounts.Services.Login;

/// <summary>
/// Makes sure that the person at the browser is the owner of the account, before something that a stranger at an open browser must not
/// be able to do.
/// </summary>
internal interface IOwnerCheckService
{
    /// <summary>
    /// Asks for the password again. An account that has none here needs a sign-in in the last five minutes instead: at the directory or
    /// the provider, the person has just shown who they are. What this allows looks once more, after <see cref="AccountLock"/>, whether the
    /// session is still open: a new password ends it.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="password">The password, when the account has one. A wrong one counts as a failed login.</param>
    /// <param name="client">The client, from <see cref="ClientAddress"/>.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <exception cref="AppException">
    /// <see cref="AccountError.WrongPassword"/>, or <see cref="AccountError.SignInAgain"/> when the sign-in is too long ago.
    /// </exception>
    Task CheckAsync(ClaimsPrincipal user, string? password, string? client, CancellationToken cancelToken);
}
