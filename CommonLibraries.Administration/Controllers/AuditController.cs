using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Filters;
using CommonLibraries.Administration.Models.Audit.DTOs;
using CommonLibraries.Administration.Services.Audit;
using CommonLibraries.Administration.Services.Export;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>Who changed what. Nothing here changes or deletes an entry.</summary>
[Route("api/administration/audit")]
[Authorize(AdministrationPermissions.AuditReader)]
internal sealed class AuditController(IAuditQueryService entries, AuditKinds kinds, IAdministrationErrors errors, TimeProvider clock)
    : AdministrationController
{
    private static readonly ExportColumn<AuditRow>[] columns =
    [
        new("At (UTC)", 20, e => e.At),
        new("Kind", 32, e => e.Kind),
        new("Actor", 24, e => e.ActorName),
        new("Actor id", 38, e => e.ActorId),
        new("Account", 24, e => e.AccountName),
        new("Account id", 38, e => e.AccountId),
        new("Target", 32, e => e.Target),
        new("Server", 20, e => e.Server),
        new("Request id", 28, e => e.RequestId),
        new("Changes", 100, e => e.Changes)
    ];

    /// <summary>A page of the entries, the newest first.</summary>
    [HttpGet]
    public Task<PaginationDTO<AuditItemDTO>> GetPage([FromQuery] AuditPageDTO page, CancellationToken cancelToken) =>
        entries.ReadPageAsync(page, cancelToken);

    /// <summary>An entry with its changes.</summary>
    [HttpGet("{id:guid}")]
    public async Task<AuditEntryDTO> GetEntry(Guid id, CancellationToken cancelToken) =>
        await entries.FindAsync(id, cancelToken) ?? throw errors.Create(AdministrationError.NotFound, "There is no such entry");

    /// <summary>All kinds that an entry can have, those of the application last.</summary>
    [HttpGet("kinds")]
    public IEnumerable<string> GetKinds() => kinds.All;

    /// <summary>The entries as a CSV file. The export is itself an entry of the audit.</summary>
    [HttpGet("export/csv"), OwnPagesOnly]
    public async Task ExportCsv([FromQuery] AuditFilterDTO filter, CancellationToken cancelToken, CsvSeparator separator = CsvSeparator.Comma) =>
        await Response.WriteCsvAsync("audit", clock.GetUtcNow(), separator, columns, await entries.ExportAsync(filter, cancelToken), cancelToken);

    /// <summary>The entries as an Excel file. The export is itself an entry of the audit.</summary>
    [HttpGet("export/xlsx"), OwnPagesOnly]
    public async Task ExportExcel([FromQuery] AuditFilterDTO filter, CancellationToken cancelToken)
    {
        errors.CheckFitsExcel(await entries.CountAsync(filter, cancelToken));
        await Response.WriteExcelAsync("audit", "Audit", clock.GetUtcNow(), columns, await entries.ExportAsync(filter, cancelToken), cancelToken);
    }
}
