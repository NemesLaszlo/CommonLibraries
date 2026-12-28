using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.Status;

namespace CommonLibraries.Administration.Services.ApiErrors;

/// <summary>Says on the status page how many errors this server could not store.</summary>
internal sealed class ApiErrorStatus(ApiErrorQueue queue) : IStatusSource
{
    public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken)
    {
        var lost = queue.LostInLastHour();
        return Task.FromResult<IReadOnlyList<StatusLine>>(
            [StatusLine.Number("ApiErrors", "NotStoredInLastHour", lost, lost == 0 ? StatusState.Ok : StatusState.Warning)]);
    }
}
