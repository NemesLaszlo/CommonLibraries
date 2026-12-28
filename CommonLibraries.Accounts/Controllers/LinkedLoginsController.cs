using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Filters;
using CommonLibraries.Accounts.Models.Login.DTOs;
using CommonLibraries.Accounts.Services.Login;
using CommonLibraries.Accounts.Services.Login.OAuth;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The logins at Microsoft, Google and Okta that the signed-in user has linked.</summary>
[ApiController]
[Route("api/account/logins")]
[Authorize(AuthenticationSchemes = SignedInUser.Scheme)]
[AllowIncompleteProfile]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class LinkedLoginsController(ILinkedLoginService logins, IProviderLoginService providers, IOwnerCheckService owner)
    : ControllerBase
{
    private Guid accountId => SignedInUser.AccountOf(User)!.Value;

    /// <summary>The linked logins.</summary>
    [HttpGet]
    public async Task<LinkedLoginDTO[]> GetLogins(CancellationToken cancelToken) =>
        [.. (await logins.ReadAsync(accountId, cancelToken)).Select(provider => new LinkedLoginDTO { Provider = provider })];

    /// <summary>
    /// Begins to link a login. The page then opens the address of the answer, where the person signs in at the provider. They come
    /// back to <c>returnUrl</c>, with <c>provider</c> and <c>error</c> in the address when it did not work.
    /// </summary>
    /// <param name="provider"><c>microsoft</c>, <c>google</c> or <c>okta</c>.</param>
    /// <param name="link">The password, and the page to come back to.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    [HttpPost("{provider}")]
    public async Task<LinkStartDTO> Link(string provider, LinkLoginDTO link, CancellationToken cancelToken)
    {
        await owner.CheckAsync(User, link.Password, ClientAddress.HashOf(HttpContext), cancelToken);
        return new LinkStartDTO { Url = await providers.StartAsync(HttpContext, provider, link.ReturnUrl, SignedInUser.SessionOf(User)) };
    }

    /// <summary>Removes a linked login. The last way to sign in cannot be removed.</summary>
    /// <param name="provider"><c>microsoft</c>, <c>google</c> or <c>okta</c>.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    [HttpDelete("{provider}")]
    public async Task<IActionResult> Unlink(string provider, CancellationToken cancelToken)
    {
        await logins.RemoveAsync(accountId, provider, cancelToken);
        return NoContent();
    }
}
