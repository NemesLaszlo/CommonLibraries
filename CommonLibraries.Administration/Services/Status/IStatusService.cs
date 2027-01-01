using CommonLibraries.Administration.Models.Status.DTOs;

namespace CommonLibraries.Administration.Services.Status;

/// <summary>Puts the status page together.</summary>
internal interface IStatusService
{
    /// <summary>Asks all sources at the same time. One that fails or takes too long has a line that says so, and the others answer.</summary>
    Task<StatusDTO> ReadAsync(CancellationToken cancelToken);
}
