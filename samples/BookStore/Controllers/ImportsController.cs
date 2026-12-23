using BookStore.Jobs;
using CommonLibraries;
using CommonLibraries.AspNetCore.LongPollingJobs;
using Microsoft.AspNetCore.Mvc;

namespace BookStore.Controllers;

/// <summary>Work that takes longer than a request should: start it, then ask for its state with the id.</summary>
[ApiController]
[Route("api/imports")]
public class ImportsController(ILongPollingJobService<ErrorCode> jobs) : ControllerBase
{
    [HttpPost]
    public Task<LongPollingJobInfoDTO<ErrorCode, ImportInput, ImportProgress, ImportResult>> Start(ImportInput input, CancellationToken cancelToken) =>
        jobs.StartJob<ImportJob, ImportInput, ImportProgress, ImportResult>(input, cancelToken: cancelToken);

    [HttpGet("{id:guid}")]
    public async Task<LongPollingJobInfoDTO<ErrorCode, ImportInput, ImportProgress, ImportResult>> Get(Guid id, CancellationToken cancelToken) =>
        await jobs.GetJobInfo<ImportInput, ImportProgress, ImportResult>(id, cancelToken: cancelToken)
            ?? throw new AppException<ErrorCode>(ErrorCode.NotFound, "There is no such import.", StatusCodes.Status404NotFound);

    [HttpDelete("{id:guid}")]
    public Task<CancelRequestResult> Cancel(Guid id, CancellationToken cancelToken) =>
        jobs.RequestCancelAsync(id, nameof(ImportJob), cancelToken);
}
