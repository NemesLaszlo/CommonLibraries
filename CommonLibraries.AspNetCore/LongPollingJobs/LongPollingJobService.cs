using System.Text.Json;
using CommonLibraries.AspNetCore.Cache;
using CommonLibraries.AspNetCore.Settings;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog.Context;

namespace CommonLibraries.AspNetCore.LongPollingJobs;

internal sealed class LongPollingJobService<TError, TDb>(
    ILogger<LongPollingJobService<TError, TDb>> log,
    IOptions<LongPollingJobsSettings> options,
    IOptions<JsonOptions> jsonOptions,
    RequestFilterSettings errors,
    RunningJobs running,
    IServiceScopeFactory scopes,
    IServiceProvider services,
    TDb db)
    : ILongPollingJobService<TError>
    where TError : struct, Enum
    where TDb : class, ILongPollingJobsDbContext
{
    // A timer takes no more milliseconds than fit into 32 bits.
    private static readonly TimeSpan longestTimeout = TimeSpan.FromDays(49);

    private readonly LongPollingJobsSettings _settings = options.Value;
    private readonly JsonSerializerOptions _json = jsonOptions.Value.JsonSerializerOptions;
    private readonly ICache? _cache = options.Value.CacheOptions == null ? null : services.GetRequiredService<ICache>();

    private TimeSpan? CancelWatchInterval => _settings.CancelWatchInterval is { } interval && interval > TimeSpan.Zero
        ? TimeSpan.FromTicks(Math.Max(interval.Ticks, TimeSpan.TicksPerSecond))
        : null;

    public Task<LongPollingJobInfoDTO<TError, TContext, string, TResult>> StartLambdaJob<TContext, TResult>(string? jobName, TContext context,
        Func<TContext, IServiceProvider, CancellationToken, Func<string, Task>, ILogger, Task<TResult>> work,
        TimeSpan? customTimeout = null, TimeSpan? customJobHoldbackTime = null, CancellationToken cancelToken = default) =>
        StartJob<LambdaJob<TError, TContext, TResult>, TContext, string, TResult>(context, customTimeout, job => job.Set(jobName, work),
            customJobHoldbackTime, cancelToken);

    public async Task<LongPollingJobInfoDTO<TError, TContext, TProgress, TResult>> StartJob<TJob, TContext, TProgress, TResult>(TContext context,
        TimeSpan? customTimeout = null, Action<TJob>? extraInit = null, TimeSpan? customJobHoldbackTime = null,
        CancellationToken cancelToken = default)
        where TJob : Job<TError, TContext, TProgress, TResult>
    {
        if (errors.HandleUnhandledException == null)
            throw new InvalidOperationException("Jobs need SetUnhandledExceptionHandler in AddMvcFilters, to store their errors.");
        var timeout = customTimeout ?? _settings.DefaultJobTimeout;
        if (timeout != Timeout.InfiniteTimeSpan && (timeout <= TimeSpan.Zero || timeout > longestTimeout))
            throw new ArgumentOutOfRangeException(nameof(customTimeout), timeout, $"A job can take up to {longestTimeout.Days} days, or Timeout.InfiniteTimeSpan.");
        // A scope of its own: the services of the request are disposed while the job still runs.
        var scope = scopes.CreateAsyncScope();
        LongPollingJobInfo info;
        TJob job;
        try
        {
            job = ActivatorUtilities.CreateInstance<TJob>(scope.ServiceProvider);
            extraInit?.Invoke(job);
            info = new LongPollingJobInfo
            {
                Id = Guid.NewGuid(),
                JobName = job.Name,
                InstanceId = _settings.InstanceId?.Invoke(services),
                Started = DateTime.UtcNow,
                Status = LongPollingJobStatus.Running,
                ContextJson = context?.ToJson(_json)
            };
            db.LongPollingJobs.Add(info);
            await db.SaveChangesAsync(cancelToken);
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }

        var id = info.Id;
        var userCancel = new CancellationTokenSource();
        running.Add(id, info.JobName, userCancel);
        log.LogInformation("Starting job {Job} with id {JobId}, which may take {Timeout}", info.JobName, id, timeout);
        // The job must not inherit the context of the request, such as its log properties.
        using (ExecutionContext.SuppressFlow())
            _ = Task.Run(() => runAsync<TJob, TContext, TProgress, TResult>(job, id, context, timeout, scope, userCancel), CancellationToken.None);
        return (await GetJobInfo<TContext, TProgress, TResult>(id, customJobHoldbackTime, cancelToken))
            ?? throw new InvalidOperationException($"The job {id} was deleted right after its start.");
    }

    public async Task<LongPollingJobInfoDTO<TError, TContext, TProgress, TResult>?> GetJobInfo<TContext, TProgress, TResult>(Guid jobId,
        TimeSpan? overrideHoldbackTime = null, CancellationToken cancelToken = default)
    {
        var answerAt = DateTime.UtcNow + (overrideHoldbackTime ?? _settings.JobStatusResponseHoldback);
        while (true)
        {
            var info = await readAsync(jobId, cancelToken);
            var left = answerAt - DateTime.UtcNow;
            if (info is not { Status: LongPollingJobStatus.Running } || left <= TimeSpan.Zero)
                return info == null ? null : LongPollingJobInfoDTO<TError, TContext, TProgress, TResult>.Build(info, _json);
            await Task.Delay(left < _settings.DelayDuration ? left : _settings.DelayDuration, cancelToken);
        }
    }

    public async Task<CancelRequestResult> RequestCancelAsync(Guid jobId, string? expectedJobName = null, CancellationToken cancelToken = default)
    {
        if (running.Cancel(jobId, expectedJobName) is { } result)
            return result;
        if (CancelWatchInterval == null)
            return CancelRequestResult.NotRunning;
        DateTime? ended = DateTime.UtcNow;
        var updated = await db.LongPollingJobs
            .Where(j => j.Id == jobId && j.Status == LongPollingJobStatus.Running && (expectedJobName == null || j.JobName == expectedJobName))
            .ExecuteUpdateAsync(set => set
                .SetProperty(j => j.Status, LongPollingJobStatus.Canceled)
                .SetProperty(j => j.Ended, ended), cancelToken);
        if (updated == 0)
            return CancelRequestResult.NotRunning;
        if (_cache != null)
            await _cache.RemoveAsync(cacheKey(jobId), cancelToken);
        return CancelRequestResult.Requested;
    }

    private static string cacheKey(Guid jobId) => $"LongPollingJobInfo_{jobId}";

    private async Task<LongPollingJobInfo?> readAsync(Guid jobId, CancellationToken cancelToken)
    {
        if (_cache == null)
            return await readFromDb();
        return await _cache.GetOrCreateAsync(cacheKey(jobId), async cache =>
        {
            var info = await readFromDb();
            cache.CloneFrom(_settings.CacheOptions!);
            // The job may end between the reading and the storing. Its last state is then replaced by this one, but not for long.
            if (info is { Status: LongPollingJobStatus.Running })
                cache.CloneFrom(CacheOptions.WithAbsoluteExpirationRelativeToNow(_settings.DelayDuration));
            return info;
        }, cancelToken);

        Task<LongPollingJobInfo?> readFromDb() => db.LongPollingJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, cancelToken);
    }

    // Runs after the request has ended: it may use only what comes from the scope of the job, and it must never throw.
    private async Task runAsync<TJob, TContext, TProgress, TResult>(TJob job, Guid id, TContext context, TimeSpan timeout,
        AsyncServiceScope scope, CancellationTokenSource userCancel)
        where TJob : Job<TError, TContext, TProgress, TResult>
    {
        await using var _ = scope;
        using var __ = userCancel;
        using var logId = LogContext.PushProperty("RequestId", $"Job-{id}");
        using var timer = new CancellationTokenSource(timeout);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(userCancel.Token, timer.Token);
        using var watchStop = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var watcher = CancelWatchInterval is { } interval ? watchForCancelAsync(id, userCancel, interval, watchStop.Token) : Task.CompletedTask;
        try
        {
            var jobDb = scope.ServiceProvider.GetRequiredService<TDb>();
            var cache = _settings.CacheOptions == null ? null : scope.ServiceProvider.GetRequiredService<ICache>();
            var (status, content) = await workAsync();
            running.End(id);
            // Another server can still have marked the job as cancelled. The end replaces that, because the job was faster.
            await store(info =>
            {
                info.Status = status;
                info.ContentJson = content;
                info.Ended = DateTime.UtcNow;
            });

            async Task<(LongPollingJobStatus, string?)> workAsync()
            {
                try
                {
                    var jobLog = scope.ServiceProvider.GetRequiredService<ILogger<TJob>>();
                    var result = await job.RunAsync(id, context, progress => store(info => info.ProgressJson = progress), _json, jobLog, stop.Token);
                    log.LogInformation("Job {JobId} finished successfully", id);
                    return (LongPollingJobStatus.Success, result);
                }
                catch (Exception ex) when (stop.IsCancellationRequested && ex.TryGetInnerException<OperationCanceledException>(out var _))
                {
                    var canceled = userCancel.IsCancellationRequested;
                    log.LogInformation("Job {JobId} was {Reason}", id, canceled ? "canceled" : "stopped by its timeout");
                    return (canceled ? LongPollingJobStatus.Canceled : LongPollingJobStatus.TimedOut, null);
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "Job {JobId} failed", id);
                    var cause = ex is AggregateException { InnerExceptions: [var first, ..] } ? first : ex;
                    var error = cause as AppException ?? errors.HandleUnhandledException!(cause);
                    return (LongPollingJobStatus.Error, error.BuildDto(id.ToString()).ToJson(_json));
                }
            }

            // Not cancellable: the end of a cancelled job has to be stored too. A context for each change, because the job may
            // have left its own one with changes that cannot be saved.
            async Task store(Action<LongPollingJobInfo> change)
            {
                await using var storeScope = scopes.CreateAsyncScope();
                var storeDb = storeScope.ServiceProvider.GetRequiredService<TDb>();
                var info = await storeDb.LongPollingJobs.FindAsync(id)
                    ?? throw new InvalidOperationException($"The job {id} is not in the database any more.");
                change(info);
                await storeDb.SaveChangesAsync();
                if (cache != null)
                    await cache.SetAsync(cacheKey(id), info, _settings.CacheOptions!);
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "The state of job {JobId} could not be stored", id);
        }
        finally
        {
            running.Remove(id);
            await watchStop.CancelAsync();
            await watcher;
        }
    }

    private async Task watchForCancelAsync(Guid id, CancellationTokenSource userCancel, TimeSpan interval, CancellationToken stopToken)
    {
        while (!stopToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, stopToken);
                await using var scope = scopes.CreateAsyncScope();
                var status = await scope.ServiceProvider.GetRequiredService<TDb>().LongPollingJobs.AsNoTracking()
                    .Where(j => j.Id == id)
                    .Select(j => (LongPollingJobStatus?)j.Status)
                    .FirstOrDefaultAsync(stopToken);
                if (status != LongPollingJobStatus.Canceled)
                    continue;
                log.LogInformation("Job {JobId} was canceled on another server", id);
                await userCancel.CancelAsync();
                return;
            }
            catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogDebug(ex, "The cancellation of job {JobId} could not be checked", id);
            }
        }
    }
}
