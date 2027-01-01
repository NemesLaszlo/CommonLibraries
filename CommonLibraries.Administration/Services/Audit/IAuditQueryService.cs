using CommonLibraries.Administration.Models.Audit.DTOs;

namespace CommonLibraries.Administration.Services.Audit;

/// <summary>Reads the audit. Names of people come from the accounts, so a deleted account has none any more.</summary>
internal interface IAuditQueryService
{
    Task<PaginationDTO<AuditItemDTO>> ReadPageAsync(AuditPageDTO page, CancellationToken cancelToken);

    /// <summary>The entry, or null when there is none with this id.</summary>
    Task<AuditEntryDTO?> FindAsync(Guid id, CancellationToken cancelToken);

    /// <summary>How many entries the filter leaves.</summary>
    Task<int> CountAsync(AuditFilterDTO filter, CancellationToken cancelToken);

    /// <summary>
    /// Writes into the audit that somebody exports it, and returns the entries, which are read from the database one after the other.
    /// Without that entry there is no export.
    /// </summary>
    Task<IAsyncEnumerable<AuditRow>> ExportAsync(AuditFilterDTO filter, CancellationToken cancelToken);
}
