using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Models.Accounts.DTOs;
using CommonLibraries.Accounts.Services.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>The permissions of the application, so that no page needs a copy of them.</summary>
[ApiController]
[Route("api/account/permissions")]
[Authorize(AppPermissions.UserReader, AuthenticationSchemes = SignedInUser.Scheme)]
[AllowIncompleteProfile]
internal sealed class PermissionsController(AppPermissions permissions) : ControllerBase
{
    /// <summary>All permissions, in the order of the enum.</summary>
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IEnumerable<PermissionDTO> Get() =>
        permissions.All.Select(p => new PermissionDTO { Name = p, Includes = permissions.IncludedIn(p) });
}
