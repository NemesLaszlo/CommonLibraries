using CommonLibraries.Accounts.Models.Login;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login.Windows;

/// <summary>Lets people in with the Windows account of their computer. The first time, they get an account.</summary>
internal interface IWindowsLoginService
{
    /// <summary>
    /// Answers a browser, which comes two or three times: first it is asked for the Windows account, and then Windows or Kerberos can want
    /// another step. At the end it goes to a page of the application, with a session or with a <see cref="ProviderLoginError"/>.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="returnUrl">The path in this application to go to afterwards; the start page when null.</param>
    Task SignInAsync(HttpContext context, string? returnUrl);
}
