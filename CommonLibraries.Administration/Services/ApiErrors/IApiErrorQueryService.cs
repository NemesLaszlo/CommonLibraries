using CommonLibraries.Administration.Models.ApiErrors.DTOs;

namespace CommonLibraries.Administration.Services.ApiErrors;

/// <summary>Reads the errors of the API for administrators.</summary>
internal interface IApiErrorQueryService
{
    /// <summary>A page of the errors.</summary>
    Task<PaginationDTO<ApiErrorItemDTO>> ReadPageAsync(ApiErrorPageDTO page, CancellationToken cancelToken);

    /// <summary>One error, or null when there is none with this id.</summary>
    Task<ApiErrorDTO?> FindAsync(Guid id, CancellationToken cancelToken);

    /// <summary>How many errors the filter leaves.</summary>
    Task<int> CountAsync(ApiErrorFilterDTO filter, CancellationToken cancelToken);

    /// <summary>
    /// All errors that the filter leaves, read while they are sent. The export is in the audit before the first one is read.
    /// </summary>
    Task<IAsyncEnumerable<ApiErrorDTO>> ExportAsync(ApiErrorFilterDTO filter, CancellationToken cancelToken);
}
