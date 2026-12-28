using CommonLibraries.Accounts.Models.Login;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Lets the people of the directory in. The first time, they get an account.</summary>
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

    /// <summary>Begins a session for somebody whom the directory has found, and who has proved who they are.</summary>
    /// <returns>
    /// The account, or <see cref="ProviderLoginError.AccountDisabled"/> or <see cref="ProviderLoginError.SetupNotDone"/>. Then there is no
    /// session.
    /// </returns>
    Task<(Guid? Id, ProviderLoginError? Error)> BeginAsync(HttpContext context, DirectoryUser user, CancellationToken cancelToken);
}
