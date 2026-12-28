using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Services.Login.Local;

/// <summary>Checks the password of a local account, and counts the wrong ones.</summary>
internal interface IPasswordCheckService
{
    /// <summary>
    /// Checks a name and a password. What they allow begins with <see cref="LockAsync"/>. It is not cancelled with the request:
    /// otherwise a stranger who leaves early would not be noticed by the listeners.
    /// </summary>
    /// <returns>The account, with the hash that the password was right for.</returns>
    /// <exception cref="AppException">
    /// <see cref="AccountError.WrongPassword"/>: there is no such account, the password is wrong, or the client has to wait.
    /// </exception>
    Task<Account> CheckAsync(string userName, string password, string? client);

    /// <summary>Asks the signed-in person for the password again. A wrong one counts as a failed login.</summary>
    /// <returns>The hash that the password was right for. What the password allows begins with <see cref="LockAsync"/>.</returns>
    /// <exception cref="AppException">The password is wrong, the client has to wait, or the account has no password here.</exception>
    Task<string> CheckOwnAsync(Guid accountId, string password, string? client, CancellationToken cancelToken);

    /// <summary>
    /// Makes sure that the password still counts. The check takes long: in the meantime the owner can have set another password, or an
    /// administrator can have disabled the account, and a stranger with the old password may not do anything after that. Call it first in
    /// the transaction of what the password allows. Until that ends, others who want to change the account wait.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <param name="verifiedHash">The hash that the password was right for.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>The account as it is now.</returns>
    /// <exception cref="AppException">
    /// <see cref="AccountError.WrongPassword"/>: there is another password now. <see cref="AccountError.NotAllowed"/>: the account is
    /// disabled.
    /// </exception>
    Task<Account> LockAsync(Guid accountId, string verifiedHash, CancellationToken cancelToken);
}
