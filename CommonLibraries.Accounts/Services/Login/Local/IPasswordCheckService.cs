using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Services.Login.Local;

/// <summary>Checks the password of a local account, and counts the wrong ones.</summary>
internal interface IPasswordCheckService
{
    /// <summary>
    /// Checks a name and a password. The caller then looks whether the account may sign in. It is not cancelled with the request:
    /// otherwise a stranger who leaves early would not be noticed by the listeners.
    /// </summary>
    /// <exception cref="AppException">
    /// <see cref="AccountError.WrongPassword"/>: there is no such account, the password is wrong, or the client has to wait.
    /// </exception>
    Task<Account> CheckAsync(string userName, string password, string? client);

    /// <summary>Asks the signed-in person for the password again. A wrong one counts as a failed login.</summary>
    /// <exception cref="AppException">The password is wrong, the client has to wait, or the account has no password here.</exception>
    Task CheckOwnAsync(Guid accountId, string password, string? client, CancellationToken cancelToken);
}
