using CommonLibraries.Accounts.Services.Login.OAuth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The login at Microsoft, Google or Okta. Browsers open these addresses as pages, so each answer leads to another page.</summary>
[ApiController]
[Route("api/account")]
[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class ProviderController(IProviderLoginService logins) : ControllerBase
{
    /// <summary>Goes to the provider.</summary>
    /// <param name="provider"><c>microsoft</c>, <c>google</c> or <c>okta</c>.</param>
    /// <param name="returnUrl">The path in this application to go to afterwards; the start page without it.</param>
    [HttpGet("login/{provider}")]
    public async Task SignIn(string provider, string? returnUrl) =>
        // Not with RedirectResult, which writes the whole address into the log.
        Response.Redirect(await logins.StartAsync(HttpContext, provider, returnUrl));

    /// <summary>Where the provider sends the browser back to.</summary>
    [HttpGet("callback/{provider}")]
    public Task Callback(string provider) => logins.CompleteAsync(HttpContext, provider);
}
