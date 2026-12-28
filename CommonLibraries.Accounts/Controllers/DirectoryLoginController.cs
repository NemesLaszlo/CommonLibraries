using CommonLibraries.Accounts.Filters;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Models.Login.DTOs;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The login with a name and password of the LDAP server or Active Directory.</summary>
[ApiController]
[Route("api/account/login/directory")]
[AllowAnonymous]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class DirectoryLoginController(IDirectoryAccountService accounts, ISignedInUserService users) : ControllerBase
{
    /// <summary>
    /// Signs in, the first time with a new account. An unknown name, a wrong password, somebody who is disabled in the directory and
    /// a client that has to wait get the same answer.
    /// </summary>
    [HttpPost]
    public async Task<SignedInUserDTO> SignIn(LoginDTO login, CancellationToken cancelToken) =>
        await users.ReadAsync(await accounts.SignInAsync(HttpContext, login.UserName, login.Password), cancelToken);
}
