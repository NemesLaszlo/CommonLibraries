using CommonLibraries.Administration.Models.Status;
using CommonLibraries.AspNetCore.HostedJobs.Infra;
using Microsoft.Extensions.Hosting;

namespace CommonLibraries.Administration.Services.Status.Sources;

/// <summary>The scheduled jobs of this server, those of the application included.</summary>
internal sealed class JobStatus(IEnumerable<IHostedService> services) : IStatusSource
{
    private const string Section = "Jobs";

    public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken) => Task.FromResult<IReadOnlyList<StatusLine>>(
        [.. services.OfType<IHostedJobWrapperService>().SelectMany(job => linesOf(job.GetStatus()))]);

    private static IEnumerable<StatusLine> linesOf(HostedJobStatus job)
    {
        var state = job.State == HostedJobState.NotStarted ? StatusState.Warning : StatusState.None;
        yield return StatusLine.Text(Section, "State", $"{job.State}", state) with { Subject = job.Name };
        if (job.LastRun is { } last)
            yield return StatusLine.Time(Section, "LastRun", last.EndedAt, last.Succeeded ? StatusState.Ok : StatusState.Error) with { Subject = job.Name };
        if (job.NextRun is { } next)
            yield return StatusLine.Time(Section, "NextRun", next) with { Subject = job.Name };
    }
}
