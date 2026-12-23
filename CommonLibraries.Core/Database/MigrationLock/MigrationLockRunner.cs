using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Core.Database.MigrationLock;

/// <summary>
/// Runs a migration under a <see cref="IMigrationLock"/>. The lock only improves on running without one: when it
/// cannot be opened or taken in time the migration runs anyway, exactly as it did before the lock existed, so the lock
/// can never stop an install that works without it, nor block a start forever.
/// </summary>
internal static class MigrationLockRunner
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(1);

    /// <summary>Migrates under the lock (disposed here), or without one when it is null.</summary>
    public static async Task RunAsync(IMigrationLock? migrationLock, Func<CancellationToken, Task> migrate, ILogger logger,
        TimeSpan timeout, TimeSpan pollInterval, CancellationToken cancelToken = default)
    {
        if (migrationLock == null)
        {
            await migrate(cancelToken);
            return;
        }
        await using (migrationLock)
        {
            var held = await tryAcquireAsync(migrationLock, logger, timeout, pollInterval, cancelToken);
            try
            {
                await migrate(cancelToken);
            }
            finally
            {
                if (held)
                    await releaseAsync(migrationLock, logger);
            }
        }
    }

    private static async Task<bool> tryAcquireAsync(IMigrationLock migrationLock, ILogger logger, TimeSpan timeout,
        TimeSpan pollInterval, CancellationToken cancelToken)
    {
        var waited = Stopwatch.StartNew();
        var waitLogged = false;
        try
        {
            await migrationLock.OpenAsync(cancelToken);
            while (!await migrationLock.TryAcquireAsync(cancelToken))
            {
                if (waited.Elapsed >= timeout)
                {
                    logger.LogWarning("The database migration lock ({Lock}) is still held by another node after {Timeout}; " +
                                      "migrating without it", migrationLock.Description, timeout);
                    return false;
                }
                if (!waitLogged)
                    logger.LogInformation("Another node is migrating the database; waiting up to {Timeout} for its " +
                                          "migration lock ({Lock})", timeout, migrationLock.Description);
                waitLogged = true;
                await Task.Delay(pollInterval, cancelToken);
            }
            logger.LogDebug("Database migration lock acquired ({Lock}) after {Waited}", migrationLock.Description, waited.Elapsed);
            return true;
        }
        catch (Exception ex) when (!cancelToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The database migration lock ({Lock}) cannot be used; migrating without it. " +
                                  "Several nodes starting together on an empty database may then fail once and recover on restart",
                migrationLock.Description);
            return false;
        }
    }

    // Never masks the migration's own exception; disposing the lock's unpooled connection frees the lock anyway.
    private static async Task releaseAsync(IMigrationLock migrationLock, ILogger logger)
    {
        try
        {
            await migrationLock.ReleaseAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Releasing the database migration lock ({Lock}) failed; closing its connection frees it",
                migrationLock.Description);
        }
    }
}
