using CommonLibraries.Accounts.Services.Login.Windows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The login with the Windows account of the computer. Browsers open this address as a page, so it leads to another page.</summary>
[ApiController]
[Route("api/account/login/windows")]
[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class WindowsLoginController(IWindowsLoginService logins) : ControllerBase
{
    /// <summary>Asks the browser for the Windows account and signs in with it, the first time with a new account.</summary>
    /// <param name="returnUrl">The path in this application to go to afterwards; the start page without it.</param>
    [HttpGet]
    public Task SignIn(string? returnUrl) => logins.SignInAsync(HttpContext, returnUrl);
}
