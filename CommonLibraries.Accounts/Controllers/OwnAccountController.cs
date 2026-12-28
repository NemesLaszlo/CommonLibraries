using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Filters;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The end of the own account.</summary>
[ApiController]
[Route("api/account/me")]
[Authorize(AuthenticationSchemes = SignedInUser.Scheme)]
[AllowIncompleteProfile]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class OwnAccountController(IOwnerCheckService owner, IAccountDeletionService deletion) : ControllerBase
{
    /// <summary>Deletes the account of the signed-in user, with everything that belongs to it. Nobody can bring it back.</summary>
    [HttpDelete]
    public async Task<IActionResult> Delete([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DeleteAccountDTO? account,
        CancellationToken cancelToken)
    {
        await owner.CheckAsync(User, account?.Password, ClientAddress.HashOf(HttpContext), cancelToken);
        await deletion.DeleteOwnAsync(User, cancelToken);
        // The session is gone with the account. This takes the cookie away.
        await HttpContext.SignOutAsync(SignedInUser.Scheme);
        return NoContent();
    }
}
