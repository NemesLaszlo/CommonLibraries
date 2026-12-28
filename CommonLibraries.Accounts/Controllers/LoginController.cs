using CommonLibraries.Accounts.Filters;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Models.Login.DTOs;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Accounts.Services.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The setup, and the login with a password of the application.</summary>
[ApiController]
[Route("api/account")]
[AllowAnonymous]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class LoginController(ILocalAccountService accounts, ISignedInUserService users, IAccountMailService mails) : ControllerBase
{
    /// <summary>Creates the first administrator and signs in. It works until there is one.</summary>
    [HttpPost("setup")]
    public async Task<SignedInUserDTO> SetUp(SetupDTO setup, CancellationToken cancelToken)
    {
        var id = await accounts.SetUpAsync(setup.UserName, setup.Email, setup.Password, cancelToken);
        mails.SendConfirmation(Request, id);
        return await users.SignInAsync(HttpContext, id, cancelToken);
    }

    /// <summary>Signs in. A name without an account, a wrong password and a client that has to wait get the same answer.</summary>
    [HttpPost("login")]
    public async Task<SignedInUserDTO> SignIn(LoginDTO login, CancellationToken cancelToken) => await users.SignInAsync(HttpContext,
        await accounts.SignInAsync(login.UserName, login.Password, ClientAddress.HashOf(HttpContext), cancelToken), cancelToken);
}
