using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Models.AppConfig.DTOs;
using CommonLibraries.Administration.Services.AppConfig;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>The settings that administrators change while the application runs.</summary>
[Route("api/administration/app-config")]
[Authorize(AdministrationPermissions.SuperAdmin)]
internal sealed class AppConfigController(IAppConfigService settings) : AdministrationController
{
    /// <summary>All settings with their values, defaults and rules.</summary>
    [HttpGet]
    public Task<AppConfigDTO> GetSettings(CancellationToken cancelToken) => settings.ReadAsync(cancelToken);

    /// <summary>Saves new values and resets others. Answers with the new state.</summary>
    [HttpPut]
    public Task<AppConfigDTO> Save([FromBody] SaveAppConfigDTO save, CancellationToken cancelToken) => settings.SaveAsync(save, cancelToken);
}
