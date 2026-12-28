using CommonLibraries.Administration;
using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using CommonLibraries.Administration.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Administration.Authorization;

[Route("test/pages/audit"), Authorize(AdministrationPermissions.AuditReader)]
internal sealed class AuditPageController(IAdministrationErrors errors) : AdministrationController
{
    [HttpGet]
    public string Read() => "in";

    [HttpPost]
    public string Write(TestInput input) => input.Text!;

    [HttpGet("download"), OwnPagesOnly]
    public string Download() => "in";

    [HttpGet("{id:guid}")]
    public string Details(Guid id) => throw errors.Create(AdministrationError.NotFound, "There is no such entry", id);
}
