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
    private static readonly ExportColumn<ApiErrorDTO>[] columns =
    [
        new("At (UTC)", 20, e => e.At),
        new("Status", 10, e => e.Status),
        new("Code", 24, e => e.Code),
        new("Message", 60, e => e.Message),
        new("Exception", 40, e => e.ExceptionType),
        new("Method", 10, e => e.Method),
        new("Path", 60, e => e.Path),
        new("User", 24, e => e.UserName),
        new("Account id", 38, e => e.AccountId),
        new("Server", 20, e => e.Server),
        new("Request id", 28, e => e.RequestId)
    ];

    /// <summary>A page of the errors, the newest first.</summary>
    [HttpGet]
    public Task<PaginationDTO<ApiErrorItemDTO>> GetPage([FromQuery] ApiErrorPageDTO page, CancellationToken cancelToken) =>
        apiErrors.ReadPageAsync(page, cancelToken);

    /// <summary>An error with its message and the id of its request.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ApiErrorDTO> GetError(Guid id, CancellationToken cancelToken) =>
        await apiErrors.FindAsync(id, cancelToken) ?? throw errors.Create(AdministrationError.NotFound, "There is no such error");

    /// <summary>The errors as a CSV file. The export is an entry of the audit.</summary>
    [HttpGet("export/csv"), OwnPagesOnly]
    public async Task ExportCsv([FromQuery] ApiErrorFilterDTO filter, CancellationToken cancelToken, CsvSeparator separator = CsvSeparator.Comma) =>
        await Response.WriteCsvAsync("api-errors", clock.GetUtcNow(), separator, columns, await apiErrors.ExportAsync(filter, cancelToken), cancelToken);

    /// <summary>The errors as an Excel file. The export is an entry of the audit.</summary>
    [HttpGet("export/xlsx"), OwnPagesOnly]
    public async Task ExportExcel([FromQuery] ApiErrorFilterDTO filter, CancellationToken cancelToken)
    {
        errors.CheckFitsExcel(await apiErrors.CountAsync(filter, cancelToken));
        await Response.WriteExcelAsync("api-errors", "API errors", clock.GetUtcNow(), columns, await apiErrors.ExportAsync(filter, cancelToken), cancelToken);
    }
}
