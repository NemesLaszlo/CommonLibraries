using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Filters;
using CommonLibraries.Administration.Models.ApiErrors.DTOs;
using CommonLibraries.Administration.Services.ApiErrors;
using CommonLibraries.Administration.Services.Export;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>The errors that the API answered with.</summary>
[Route("api/administration/api-errors")]
[Authorize(AdministrationPermissions.ErrorAuditReader)]
internal sealed class ApiErrorsController(IApiErrorQueryService apiErrors, IAdministrationErrors errors, TimeProvider clock) : AdministrationController
{
    private static readonly string[] columns =
        ["At (UTC)", "Status", "Code", "Message", "Exception", "Method", "Path", "User", "Account id", "Server", "Request id"];

    /// <summary>A page of the errors, the newest first.</summary>
    [HttpGet]
    public Task<PaginationDTO<ApiErrorItemDTO>> GetPage([FromQuery] ApiErrorPageDTO page, CancellationToken cancelToken) =>
        apiErrors.ReadPageAsync(page, cancelToken);

    /// <summary>An error with its message and the id of its request.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ApiErrorDTO> GetError(Guid id, CancellationToken cancelToken) =>
        await apiErrors.FindAsync(id, cancelToken) ?? throw errors.Create(AdministrationError.NotFound, "There is no such error");

    /// <summary>The errors as a CSV file. The export is an entry of the audit.</summary>
    [HttpGet("export"), OwnPagesOnly]
    public async Task Export([FromQuery] ApiErrorFilterDTO filter, CancellationToken cancelToken, CsvSeparator separator = CsvSeparator.Comma) =>
        await Response.WriteCsvAsync("api-errors", clock.GetUtcNow(), separator, columns, await apiErrors.ExportAsync(filter, cancelToken),
            e => [e.At, e.Status, e.Code, e.Message, e.ExceptionType, e.Method, e.Path, e.UserName, e.AccountId, e.Server, e.RequestId], cancelToken);
}
