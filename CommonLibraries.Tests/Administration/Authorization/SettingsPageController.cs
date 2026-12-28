using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Administration.Authorization;

[Route("test/pages/settings"), Authorize(AdministrationPermissions.SuperAdmin)]
internal sealed class SettingsPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}
