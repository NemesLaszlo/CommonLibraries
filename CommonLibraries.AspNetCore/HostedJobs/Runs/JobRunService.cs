using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.HostedJobs.Runs;

internal sealed class JobRunService(IServiceScopeFactory scopes, TimeProvider time, ILogger<JobRunService> log) : IJobRunService
{
    // Timers vary by milliseconds, and in spring a daily job at a fixed time comes after 23 hours. If the whole interval had to be over, the
    // job would then wait for another one.
    private const double NeededPart = 0.9;

    private static readonly TimeSpan oneMinute = TimeSpan.FromMinutes(1);

    public async Task<bool> TryClaimAsync(string job, HostedJobSettings settings, CancellationToken cancelToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(job);
        // SQLite would store a longer name, and the other engines would refuse it.
        if (job.Length > JobRun.NameLength)
            throw new ArgumentException($"The name of a job can have {JobRun.NameLength} characters.", nameof(job));

        var interval = new HostedJobSchedule(settings.IntervalSettings).Interval;
        // A scope of its own: the context of the caller can have changes that are not ready to be saved.
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IJobRunDbContext>();
        if (await claimAsync(db, job, interval, cancelToken))
            return true;

        // A job that runs every few seconds would fill the log with this line.
        var level = interval < oneMinute ? LogLevel.Debug : LogLevel.Information;
        log.Log(level, "Hosted job: '{Job}' ran less than {Interval} ago on one of the servers, so this one skips it", job, interval);
        return false;
    }

    private async Task<bool> claimAsync(IJobRunDbContext db, string job, TimeSpan interval, CancellationToken cancelToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var lastBefore = now - interval * NeededPart;
        // A claim from the future is from a server whose clock was wrong, and would stop the job until that time.
        var latest = now + interval;

        // The database looks at the condition and changes the row in one step, so two servers cannot both change it.
        var changed = await db.JobRuns
            .Where(r => r.Job == job && (r.LastClaim <= lastBefore || r.LastClaim > latest))
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.LastClaim, now), cancelToken);
        if (changed == 1)
            return true;

        if (await db.JobRuns.AnyAsync(r => r.Job == job, cancelToken))
            return false;

        // Of several servers that add the first row, the key lets one through.
        db.JobRuns.Add(new JobRun { Job = job, LastClaim = now });
        return await db.TrySaveUniqueAsync(cancelToken);
    }
}
