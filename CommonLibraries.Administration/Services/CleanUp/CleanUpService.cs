using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.CleanUp;

internal sealed class CleanUpService(IAdministrationDbContext db, LogFileCleaner logFiles, IOptionsMonitor<AuditSettings> audit,
    IOptionsMonitor<ApiErrorSettings> apiErrors, TimeProvider clock, ILogger<CleanUpService> log) : ICleanUpService
{
    // After a much shorter KeepFor, millions of rows can be too old. In parts, none of the statements holds its locks for long.
    private static readonly TimeSpan part = TimeSpan.FromDays(1);

    public async Task RunAsync(CancellationToken cancelToken)
    {
        var problems = new List<Exception>();
        var entries = await tryAsync(() => deleteEntriesAsync(cancelToken), problems, cancelToken);
        var errors = await tryAsync(() => deleteErrorsAsync(cancelToken), problems, cancelToken);
        var files = await tryAsync(() => Task.FromResult(logFiles.Run()), problems, cancelToken);

        if (entries + errors + files > 0)
            log.LogInformation("Deleted because of their age: {Entries} audit entries, {Errors} API errors and {Files} log files of other servers",
                entries, errors, files);
        if (problems.Count > 0)
            throw new AggregateException("A part of the clean-up failed. The next run tries it again.", problems);
    }

    /// <summary>Does one part. When it fails, the others still get their turn.</summary>
    private static async Task<int> tryAsync(Func<Task<int>> work, List<Exception> problems, CancellationToken cancelToken)
    {
        try
        {
            return await work();
        }
        catch (Exception ex) when (!cancelToken.IsCancellationRequested)
        {
            problems.Add(ex);
            return 0;
        }
    }

    private Task<int> deleteEntriesAsync(CancellationToken cancelToken) => deleteAsync(audit.CurrentValue.KeepFor,
        () => db.AuditEntries.MinAsync(e => (DateTime?)e.At, cancelToken),
        until => db.AuditEntries.Where(e => e.At < until).ExecuteDeleteAsync(cancelToken));

    private Task<int> deleteErrorsAsync(CancellationToken cancelToken) => deleteAsync(apiErrors.CurrentValue.KeepFor,
        () => db.ApiErrors.MinAsync(e => (DateTime?)e.At, cancelToken),
        until => db.ApiErrors.Where(e => e.At < until).ExecuteDeleteAsync(cancelToken));

    private async Task<int> deleteAsync(TimeSpan keepFor, Func<Task<DateTime?>> findOldest, Func<DateTime, Task<int>> deleteUntil)
    {
        // Whole seconds, because the databases round smaller parts in different ways. A row could then count as too old here and not there.
        var now = clock.GetUtcNow().UtcDateTime;
        var end = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)) - keepFor;

        var deleted = 0;
        var oldest = await findOldest();
        while (oldest < end)
        {
            var until = oldest.Value + part;
            deleted += await deleteUntil(until < end ? until : end);
            oldest = await findOldest();
        }
        return deleted;
    }
}
