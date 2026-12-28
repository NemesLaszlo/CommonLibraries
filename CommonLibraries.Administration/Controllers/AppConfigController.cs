using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Models.AppConfig.DTOs;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Services.AppConfig.Logo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>The settings that administrators change while the application runs.</summary>
[Route("api/administration/app-config")]
[Authorize(AdministrationPermissions.SuperAdmin)]
internal sealed class AppConfigController(IAppConfigService settings, ILogoService logos) : AdministrationController
{
    /// <summary>All settings with their values, defaults and rules.</summary>
    [HttpGet]
    public Task<AppConfigDTO> GetSettings(CancellationToken cancelToken) => settings.ReadAsync(cancelToken);

    /// <summary>Saves new values and resets others. Answers with the new state.</summary>
    [HttpPut]
    public Task<AppConfigDTO> Save([FromBody] SaveAppConfigDTO save, CancellationToken cancelToken) => settings.SaveAsync(save, cancelToken);

    /// <summary>Saves a new logo. The body of the request is the picture. Answers with the new state.</summary>
    [HttpPut("logo")]
    public async Task<AppConfigDTO> SaveLogo([FromQuery, Required] long? version, CancellationToken cancelToken)
    {
        await logos.SaveAsync(version!.Value, Request.Body, cancelToken);
        return await settings.ReadAsync(cancelToken);
    }

    /// <summary>Removes the logo. Answers with the new state.</summary>
    [HttpDelete("logo")]
    public async Task<AppConfigDTO> RemoveLogo([FromQuery, Required] long? version, CancellationToken cancelToken)
    {
        await logos.RemoveAsync(version!.Value, cancelToken);
        return await settings.ReadAsync(cancelToken);
    }
}
