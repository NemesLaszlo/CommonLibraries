using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Lets people in with their name and password of the directory. The first time, they get an account.</summary>
internal interface IDirectoryAccountService
{
    /// <summary>
    /// Checks a name and a password, and begins a session. It is not cancelled with the request: the directory counts a wrong password
    /// also when nobody waits for the answer, so the limits have to count it too.
    /// </summary>
    /// <returns>The account.</returns>
    /// <exception cref="AppException">
    /// <see cref="AccountError.WrongPassword"/>: nobody has this name, the password is wrong, the person is disabled in the directory, or
    /// the client has to wait. <see cref="AccountError.DirectoryUnavailable"/>: the directory does not answer.
    /// <see cref="AccountError.NotAllowed"/>: the login is off, the account is disabled, or the setup is not done.
    /// </exception>
    Task<Guid> SignInAsync(HttpContext context, string userName, string password);
}
