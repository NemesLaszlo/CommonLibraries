using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Administration.Authorization;

[Route("test/pages/log-files"), Authorize(AdministrationPermissions.LogFilesReader)]
internal sealed class LogFilesPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}
