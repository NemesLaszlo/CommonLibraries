using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Filters;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Services;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Mail;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The accounts, for the page of the users.</summary>
[ApiController]
[Route("api/account/users")]
[Authorize(AppPermissions.UserReader, AuthenticationSchemes = SignedInUser.Scheme)]
[AllowIncompleteProfile]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal sealed class UsersController(IAccountQueryService accounts, IAccountAdministrationService administration, PublicAddress address)
    : ControllerBase
{
    private Guid actorId => SignedInUser.AccountOf(User)!.Value;

    /// <summary>One page of the accounts.</summary>
    [HttpGet]
    public Task<PaginationDTO<AccountDTO>> GetPage([FromQuery] QueryAccountDTO query, CancellationToken cancelToken) =>
        accounts.ReadPageAsync(query, cancelToken);

    /// <summary>Replaces the permissions that administrators gave to an account. They count at its next request.</summary>
    [HttpPut("{id:guid}/permissions")]
    [Authorize(AppPermissions.SuperAdmin)]
    public async Task<AccountDTO> ChangePermissions(Guid id, ChangePermissionsDTO change, CancellationToken cancelToken)
    {
        await administration.SetPermissionsAsync(actorId, id, change.Permissions!, cancelToken);
        return await accounts.ReadAsync(id, cancelToken);
    }

    /// <summary>Disables an account, which signs its user out everywhere, or enables it again.</summary>
    [HttpPut("{id:guid}/disabled")]
    [Authorize(AppPermissions.UserAdmin)]
    public async Task<AccountDTO> ChangeDisabled(Guid id, ChangeDisabledDTO change, CancellationToken cancelToken)
    {
        await administration.SetDisabledAsync(actorId, id, change.Disabled!.Value, cancelToken);
        return await accounts.ReadAsync(id, cancelToken);
    }

    /// <summary>Makes a link to a new password, for somebody who gets no emails. The administrator hands it over.</summary>
    [HttpPost("{id:guid}/reset-link")]
    [Authorize(AppPermissions.UserAdmin)]
    public async Task<ResetLinkDTO> CreateResetLink(Guid id, CancellationToken cancelToken)
    {
        var token = await administration.CreateResetTokenAsync(actorId, id, cancelToken);
        // Without PublicUrl the address is that of the request. The administrator made it, so nobody can put another site into the link.
        return new ResetLinkDTO { Link = $"{address.Of(Request)}{IAccountMailSender.ResetPasswordPage}?token={token}" };
    }

    /// <summary>Deletes an account, with everything that belongs to it. Nobody can bring it back.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(AppPermissions.UserAdmin)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancelToken)
    {
        await administration.DeleteAsync(actorId, id, cancelToken);
        return NoContent();
    }
}
