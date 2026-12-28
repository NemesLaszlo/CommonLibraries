using CommonLibraries.Administration.Models.ApiErrors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Administration.Services.ApiErrors;

/// <summary>
/// Stores the errors of <see cref="ApiErrorQueue"/> in the background. When the database does not take them they are lost, and only
/// counted: the log has every error anyway, and a database in trouble must not get more work from here.
/// </summary>
internal sealed class ApiErrorWriter(ApiErrorQueue queue, IServiceScopeFactory scopes, TimeProvider clock, ILogger<ApiErrorWriter> log)
    : BackgroundService
{
    private const int BatchSize = 100;

    // After a failure, so a database that is away is asked twelve times in a minute at most.
    private static readonly TimeSpan pause = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan reportInterval = TimeSpan.FromMinutes(1);

    // Whoever stops an application often ends it by force after some seconds.
    private static readonly TimeSpan longestStop = TimeSpan.FromSeconds(5);

    private Exception? _reason;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.WhenAll(storeAsync(stoppingToken), reportAsync(stoppingToken));
        report();
    }

    private async Task storeAsync(CancellationToken stopping)
    {
        using var limit = new CancellationTokenSource();
        await using var stop = stopping.Register(() => limit.CancelAfter(longestStop));
        while (await waitAsync(queue.Reader.WaitToReadAsync(stopping).AsTask()))
            if (!await tryStoreAsync(limit.Token))
                await waitAsync(Task.Delay(pause, clock, stopping));
        // The server has answered its last request, so nothing comes any more.
        while (queue.Reader.Count > 0 && await tryStoreAsync(limit.Token))
        {
        }
        queue.CountLost(queue.Reader.Count);
    }

    private async Task<bool> tryStoreAsync(CancellationToken cancelToken)
    {
        var errors = new List<ApiError>();
        while (errors.Count < BatchSize && queue.Reader.TryRead(out var error))
            errors.Add(error);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IAdministrationDbContext>();
            db.ApiErrors.AddRange(errors);
            await db.SaveChangesAsync(cancelToken);
            return true;
        }
        catch (Exception ex)
        {
            queue.CountLost(errors.Count);
            Volatile.Write(ref _reason, ex);
            return false;
        }
    }

    private async Task reportAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(reportInterval, clock);
        while (await waitAsync(timer.WaitForNextTickAsync(stopping).AsTask()))
            report();
    }

    /// <summary>One line for all lost errors, because a line for each would be the flood that the limits stop.</summary>
    private void report()
    {
        var lost = queue.TakeLost();
        if (lost == 0)
            return;
        var reason = Interlocked.Exchange(ref _reason, null);
        if (reason != null)
            log.LogWarning(reason, "{Count} errors of the API are not on the page of the administrators, because the database did not take them. " +
                "Check that the database can be reached and has the table ApiErrors. The log has every error", lost);
        else
            log.LogWarning("{Count} errors of the API are not on the page of the administrators, because too many came in a minute. The log has " +
                "every error. The limit is Administration:ApiErrors:MaxPerMinute, and a third of it for one account", lost);
    }

    /// <summary>False when the application stops.</summary>
    private static async Task<bool> waitAsync(Task task)
    {
        try
        {
            await task;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
