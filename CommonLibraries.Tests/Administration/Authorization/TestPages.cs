using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using CommonLibraries.Administration.Filters;
using CommonLibraries.Administration.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.Authorization;

/// <summary>Pages of the administration that only the tests have, one for each permission.</summary>
internal sealed class TestPages : IApplicationFeatureProvider<ControllerFeature>
{
    public static void Add(WebApplicationBuilder builder) =>
        builder.Services.AddControllers().ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new TestPages()));

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var type in typeof(TestPages).Assembly.DefinedTypes.Where(t => t.IsSubclassOf(typeof(AdministrationController))))
            feature.Controllers.Add(type);
    }
}

internal sealed record TestInput([Required, MaxLength(5)] string? Text);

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

[Route("test/pages/errors"), Authorize(AdministrationPermissions.ErrorAuditReader)]
internal sealed class ErrorsPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}

[Route("test/pages/log-files"), Authorize(AdministrationPermissions.LogFilesReader)]
internal sealed class LogFilesPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}

[Route("test/pages/status"), Authorize(AdministrationPermissions.StatusReader)]
internal sealed class StatusPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}

[Route("test/pages/settings"), Authorize(AdministrationPermissions.SuperAdmin)]
internal sealed class SettingsPageController : AdministrationController
{
    [HttpGet]
    public string Read() => "in";
}
