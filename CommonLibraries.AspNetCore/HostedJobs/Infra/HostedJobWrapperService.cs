using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Context;

namespace CommonLibraries.AspNetCore.HostedJobs.Infra;

/// <summary>
/// Runs one hosted job on its <see cref="HostedJobSchedule"/>. A one-shot timer is armed for each slot, in steps of at
/// most <see cref="maxTimerWait"/>, so any interval works and a system clock change is picked up. A settings change
/// re-plans the next slot on the job's slot grid. A failing run is logged and never stops the schedule, and the run in
/// progress is cancelled when the host stops.
/// </summary>
internal sealed class HostedJobWrapperService<TJob, TSettings>(
    TJob job,
    ILogger<HostedJobWrapperService<TJob, TSettings>> log,
    IServiceProvider sp,
    HostedJobInitService jobInitService)
    : IHostedJobWrapperService, IDisposable
    where TJob : IHostedJob<TSettings>
    where TSettings : HostedJobSettings
{
    private static readonly TimeSpan maxTimerWait = TimeSpan.FromHours(1);

    private readonly object gate = new();
    private readonly CancellationTokenSource stopping = new();
    private IDisposable? changeListener;

    // The fields below are guarded by the gate.
    private Timer? timer;
    // Identifies the armed timer: a callback of a replaced timer that was already queued sees another value and does nothing.
    private long timerGeneration;
    private TSettings? settings;
    private HostedJobSchedule? schedule;
    private HostedJobSlot? nextSlot;
    private HostedJobSlot? lastSlot;
    private Task runningJob = Task.CompletedTask;
    private HostedJobRun? lastRun;

    public string Name => job.Name;

    public Type JobType => typeof(TJob);

    public void Initialize()
    {
        var monitor = job.GetSettings();
        reloadConfig(monitor.CurrentValue);
        changeListener = monitor.OnChange((jobSettings, _) => reloadConfig(jobSettings));
    }

    public HostedJobStatus GetStatus()
    {
        lock (gate)
            return new HostedJobStatus(job.Name, stateNow(), lastRun, nextSlot?.Utc);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        jobInitService.AddService(this);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        stopping.Cancel();
        changeListener?.Dispose();
        Task running;
        lock (gate)
        {
            nextSlot = null;
            armTimer();
            running = runningJob;
        }
        // As BackgroundService does: the cancelled run may finish until the host's shutdown timeout.
        await Task.WhenAny(running, Task.Delay(Timeout.Infinite, cancellationToken));
        if (!running.IsCompleted)
            log.LogWarning("Hosted job: '{Job}' did not stop before the shutdown timeout", job.Name);
    }

    // The token source stays: a run that outlives the shutdown still reads its token.
    public void Dispose()
    {
        changeListener?.Dispose();
        lock (gate)
            timer?.Dispose();
    }

    // Under the gate.
    private HostedJobState stateNow()
    {
        if (settings == null)
            return HostedJobState.NotStarted;
        if (!runningJob.IsCompleted)
            return HostedJobState.Running;
        return nextSlot == null ? HostedJobState.Off : HostedJobState.Waiting;
    }

    private void remember(bool succeeded)
    {
        lock (gate)
            lastRun = new HostedJobRun(DateTime.UtcNow, succeeded);
    }

    private void reloadConfig(TSettings newSettings)
    {
        // Also called from settings change notifications: an exception here would fail whoever reloaded the configuration.
        try
        {
            log.LogInformation("Reconfiguring schedule for hosted service: '{Job}'", job.Name);
            var newSchedule = newSettings.Enabled ? new HostedJobSchedule(newSettings.IntervalSettings) : null;
            HostedJobSlot planned;
            lock (gate)
            {
                if (stopping.IsCancellationRequested)
                    return;
                settings = newSettings;
                schedule = newSchedule;
                // A due slot is being fired by the armed timer right now; that callback runs it and plans the next one on the new schedule.
                if (newSchedule != null && nextSlot is { } pending && pending.Utc <= DateTime.UtcNow)
                    return;
                nextSlot = newSchedule?.NextSlot(DateTime.UtcNow, lastSlot);
                armTimer();
                if (nextSlot == null)
                    return;
                planned = nextSlot;
            }
            logPlan(newSettings, planned);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Hosted job: '{Job}' could not be scheduled", job.Name);
        }
    }

    private void logPlan(TSettings jobSettings, HostedJobSlot planned)
    {
        if (jobSettings.IntervalSettings?.Interval is { } configured && configured != planned.Schedule.Interval)
            log.LogWarning("Hosted job: '{Job}' cannot use the interval {Configured}; {Interval} is used instead",
                job.Name, configured, planned.Schedule.Interval);
        if (planned.Schedule.Interval > HostedJobSchedule.DefaultInterval
            && jobSettings.IntervalSettings is { } filters && (filters.DayFilter is { Length: > 0 } || filters.DateFilter is { Length: > 0 }))
            log.LogWarning("Hosted job: '{Job}' has an interval of several days and a day filter, which may never meet. Use an interval of one day with the filter",
                job.Name);
        var wait = planned.Utc - DateTime.UtcNow;
        log.LogInformation("Hosted job: '{Job}' starting. Interval: {Interval}. Time to wait until first run: {Wait} (at {NextRun})",
            job.Name, planned.Schedule.Interval, wait > TimeSpan.Zero ? wait : TimeSpan.Zero, planned.WallTime);
    }

    // Under the gate: replaces the armed timer by one for nextSlot, or by none.
    private void armTimer()
    {
        var generation = ++timerGeneration;
        timer?.Dispose();
        timer = null;
        if (nextSlot == null)
            return;
        // The callbacks must not inherit the context of whoever (re)scheduled the job, such as a request's log properties.
        using (ExecutionContext.SuppressFlow())
            timer = new Timer(onTimer, generation, timerWait(nextSlot), Timeout.InfiniteTimeSpan);
    }

    private static TimeSpan timerWait(HostedJobSlot slot)
    {
        var wait = slot.Utc - DateTime.UtcNow;
        if (wait <= TimeSpan.Zero)
            return TimeSpan.Zero;
        if (wait > maxTimerWait)
            return maxTimerWait;
        // Rounded up to whole milliseconds, so rounding never makes the timer fire before the slot.
        return TimeSpan.FromMilliseconds(Math.Ceiling(wait.TotalMilliseconds));
    }

    private void onTimer(object? state)
    {
        try
        {
            lock (gate)
            {
                if ((long)state! != timerGeneration || stopping.IsCancellationRequested
                    || nextSlot is not { } due || schedule == null || settings == null)
                    return;
                if (due.Utc > DateTime.UtcNow)
                {
                    // One step of a long wait, or a timer that fired early.
                    armTimer();
                    return;
                }
                lastSlot = due;
                nextSlot = schedule.NextSlot(DateTime.UtcNow, due);
                armTimer();
                startRun(settings, due);
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Hosted job: '{Job}' could not be started", job.Name);
        }
    }

    // Under the gate.
    private void startRun(TSettings runSettings, HostedJobSlot slot)
    {
        if (!runningJob.IsCompleted)
        {
            log.LogInformation("Hosted job: '{Job}' is already running, job aborted", job.Name);
            return;
        }
        if (isFilteredOut(runSettings.IntervalSettings, slot.WallTime))
            return;
        // Task.Run: the job's synchronous part must never run under the gate.
        runningJob = Task.Run(() => runAsync(runSettings));
    }

    private bool isFilteredOut(IntervalSettings? filters, DateTime slotTime)
    {
        if (filters?.DayFilter is { Length: > 0 } && !filters.DayFilter.Contains(slotTime.DayOfWeek))
        {
            log.LogInformation("Hosted job: '{Job}' does not match day filter ({Filter}), job aborted",
                job.Name, string.Join(",", filters.DayFilter.Select(Enum.GetName)));
            return true;
        }
        if (filters?.DateFilter is { Length: > 0 } && !filters.DateFilter.Contains(slotTime.Day))
        {
            log.LogInformation("Hosted job: '{Job}' does not match date filter ({Filter}), job aborted",
                job.Name, string.Join(",", filters.DateFilter));
            return true;
        }
        if (filters?.MonthFilter is { Length: > 0 } && !filters.MonthFilter.Contains(slotTime.Month))
        {
            log.LogInformation("Hosted job: '{Job}' does not match month filter ({Filter}), job aborted",
                job.Name, string.Join(",", filters.MonthFilter));
            return true;
        }
        return false;
    }

    private async Task runAsync(TSettings runSettings)
    {
        using var _ = LogContext.PushProperty("RequestId", $"HostedJob '{job.Name}'");
        try
        {
            var cancelToken = stopping.Token;
            cancelToken.ThrowIfCancellationRequested();
            await using var scope = sp.CreateAsyncScope();
            await job.Run(runSettings, scope.ServiceProvider, cancelToken);
            remember(succeeded: true);
            // A job that runs every few seconds would fill the log with this line.
            var isFrequent = runSettings.IntervalSettings?.Interval < TimeSpan.FromMinutes(1);
            log.Log(isFrequent ? LogLevel.Debug : LogLevel.Information, "Hosted job: '{Job}' completed successfully", job.Name);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            log.LogInformation("Hosted job: '{Job}' canceled", job.Name);
        }
        catch (Exception ex)
        {
            remember(succeeded: false);
            log.LogError(ex, "Hosted job: '{Job}' failed", job.Name);
        }
    }
}
