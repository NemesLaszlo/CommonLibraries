using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Administration.Authorization;

[Route("test/pages/status"), Authorize(AdministrationPermissions.StatusReader)]
internal sealed class StatusPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}
