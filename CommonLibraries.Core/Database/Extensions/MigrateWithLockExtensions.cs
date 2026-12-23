using CommonLibraries.Core.Database.MigrationLock;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;

namespace CommonLibraries;

/// <summary>Migrates a database that several application nodes may start on at the same time.</summary>
public static class MigrateWithLockExtensions
{
    /// <summary>
    /// <c>MigrateAsync</c> under a cross-node migration lock, so that several
    /// nodes starting together on an empty database do not race on the first migration: one node creates and migrates
    /// the database while the others wait, then find no pending migration. The lock lives on its own connection and is
    /// held only while migrating (PostgreSQL transaction-level advisory lock and SQL Server session application lock
    /// in the maintenance database, MySQL named lock; none for SQLite). When the lock cannot be used or is not granted within <paramref name="lockTimeout"/>
    /// (default 10 minutes), the database is migrated without it, as <c>MigrateAsync</c> alone does.
    /// </summary>
    public static Task MigrateWithLockAsync(this DatabaseFacade database, ILogger logger, TimeSpan? lockTimeout = null,
        CancellationToken cancelToken = default) =>
        MigrateWithLockAsync(database, null, logger, lockTimeout, cancelToken);

    /// <summary>
    /// <see cref="MigrateWithLockAsync(DatabaseFacade, ILogger, TimeSpan?, CancellationToken)"/> to
    /// <paramref name="targetMigration"/>, which both applies and rolls back migrations, as
    /// <see cref="DatabaseExtensions.MigrateAsync(DatabaseFacade, string, CancellationToken)"/> does; null migrates to the latest.
    /// </summary>
    public static async Task MigrateWithLockAsync(this DatabaseFacade database, string? targetMigration, ILogger logger,
        TimeSpan? lockTimeout = null, CancellationToken cancelToken = default)
    {
        await ClearStaleSqliteMigrationLockAsync(database, logger, cancelToken);
        IMigrationLock? migrationLock;
        try
        {
            migrationLock = MigrationLockFactory.Create(database, logger);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The database migration lock cannot be used for {Provider}; migrating without it",
                database.ProviderName);
            migrationLock = null;
        }
        await MigrationLockRunner.RunAsync(migrationLock,
            ct => targetMigration == null ? database.MigrateAsync(ct) : database.MigrateAsync(targetMigration, ct),
            logger, lockTimeout ?? MigrationLockRunner.DefaultTimeout, MigrationLockRunner.DefaultPollInterval, cancelToken);
    }

    /// <summary>
    /// EF Core 9+ takes its own migration lock (table <c>__EFMigrationsLock</c>). On SQLite the lock is a row that is only
    /// removed when the migration finishes; a process killed mid-migration leaves it behind and every later start would
    /// wait on it forever. SQLite is a single-node database (no cross-node lock is used for it either), so a row present
    /// at start-up is always stale and is removed, with a warning.
    /// </summary>
    private static async Task ClearStaleSqliteMigrationLockAsync(DatabaseFacade database, ILogger logger, CancellationToken ct)
    {
        if (database.ProviderName != MigrationLockFactory.SqliteProvider)
            return;
        try
        {
            if (!await database.CanConnectAsync(ct))
                return;
            var tables = await database.SqlQueryRaw<long>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsLock'").ToListAsync(ct);
            if (tables.Count == 0 || tables[0] == 0)
                return;
            var removed = await database.ExecuteSqlRawAsync("DELETE FROM \"__EFMigrationsLock\"", ct);
            if (removed > 0)
                logger.LogWarning("Removed a stale SQLite migration lock left by an earlier start that did not finish migrating; migrating now");
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not check the SQLite migration lock table; migrating without the check");
        }
    }
}
