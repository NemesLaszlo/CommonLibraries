using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Administration.Authorization;

[Route("test/pages/errors"), Authorize(AdministrationPermissions.ErrorAuditReader)]
internal sealed class ErrorsPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}
