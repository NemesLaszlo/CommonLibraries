using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>
/// What all pages of the administration have in common: they are for signed-in users, also for an administrator who has not filled
/// in a profile, and no browser or proxy keeps an answer. Each controller names the permission it needs besides.
/// </summary>
[ApiController]
[Authorize(AuthenticationSchemes = SignedInUser.Scheme)]
[AllowIncompleteProfile]
[CheckInput]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
internal abstract class AdministrationController : ControllerBase;
