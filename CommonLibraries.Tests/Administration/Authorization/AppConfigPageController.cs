using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Administration.Authorization;

[Route("test/pages/app-config"), Authorize(AdministrationPermissions.SuperAdmin)]
internal sealed class AppConfigPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}
