using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Models.Status.DTOs;
using CommonLibraries.Administration.Services.Status;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>How the application is doing, as the server that answers sees it.</summary>
[Route("api/administration/status")]
[Authorize(AdministrationPermissions.StatusReader)]
internal sealed class StatusController(IStatusService status) : AdministrationController
{
    /// <summary>All lines of the page.</summary>
    [HttpGet]
    public Task<StatusDTO> Get(CancellationToken cancelToken) => status.ReadAsync(cancelToken);
}
