using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Models.Settings.DTOs;
using CommonLibraries.Administration.Services.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>The settings that administrators change while the application runs.</summary>
[Route("api/administration/settings")]
[Authorize(AdministrationPermissions.SuperAdmin)]
internal sealed class SettingsController(ISettingsPageService settings) : AdministrationController
{
    /// <summary>All settings with their values, defaults and rules.</summary>
    [HttpGet]
    public Task<SettingsDTO> GetSettings(CancellationToken cancelToken) => settings.ReadAsync(cancelToken);

    /// <summary>Saves new values and resets others. Answers with the new state.</summary>
    [HttpPut]
    public Task<SettingsDTO> Save([FromBody] SaveSettingsDTO save, CancellationToken cancelToken) => settings.SaveAsync(save, cancelToken);
}
