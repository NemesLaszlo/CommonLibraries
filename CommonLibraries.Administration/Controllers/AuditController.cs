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
    private static readonly string[] columns =
        ["At (UTC)", "Kind", "Actor", "Actor id", "Account", "Account id", "Target", "Server", "Request id", "Changes"];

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
    [HttpGet("export"), OwnPagesOnly]
    public async Task Export([FromQuery] AuditFilterDTO filter, CancellationToken cancelToken, CsvSeparator separator = CsvSeparator.Comma) =>
        await Response.WriteCsvAsync("audit", clock.GetUtcNow(), separator, columns, await entries.ExportAsync(filter, cancelToken),
            e => [e.At, e.Kind, e.ActorName, e.ActorId, e.AccountName, e.AccountId, e.Target, e.Server, e.RequestId, e.Changes], cancelToken);
}
