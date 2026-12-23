using System.Data.Common;
using System.Globalization;

namespace CommonLibraries.Core.Database.MigrationLock;

/// <summary>
/// PostgreSQL: a transaction-level advisory lock, held by a transaction that stays open on the lock connection while the
/// migration runs on EF Core's own connection. Transaction-scoped rather than session-scoped so that it also works
/// behind a transaction-pooling proxy (PgBouncer pool_mode=transaction, e.g. Azure Flexible Server's built-in one):
/// the open transaction pins one server session, and committing or rolling it back always frees the lock, whereas a
/// session lock could be taken and "released" on different server sessions and then leak in a session the proxy keeps.
/// Advisory locks are per database, so every node must lock in the same one. A server-side
/// idle_in_transaction_session_timeout shorter than the migration ends the lock early: the rest of that migration then
/// runs unprotected, as every migration did before the lock existed, and the release only logs a warning.
/// </summary>
internal sealed class PostgresMigrationLock(DbProviderFactory factory, IReadOnlyList<string> connectionStrings, long key)
    : SessionMigrationLock(factory, connectionStrings)
{
    private DbTransaction? _transaction;

    protected override string LockDescription => $"PostgreSQL advisory lock {key}";

    protected override async Task<bool> TryAcquireAsync(DbConnection connection, CancellationToken cancelToken)
    {
        await endTransactionAsync(commit: false);
        _transaction = await connection.BeginTransactionAsync(cancelToken);
        var acquired = await ExecuteScalarAsync(connection, "SELECT pg_try_advisory_xact_lock(@key)", "@key", key,
            cancelToken, _transaction) is true;
        if (!acquired)
            await endTransactionAsync(commit: false);
        return acquired;
    }

    protected override Task ReleaseAsync(DbConnection connection, CancellationToken cancelToken) =>
        endTransactionAsync(commit: true);

    protected override async ValueTask DisposeLockStateAsync()
    {
        if (_transaction != null)
            await _transaction.DisposeAsync();
        _transaction = null;
    }

    // Ending the transaction (commit or rollback) is what frees a transaction-level advisory lock.
    private async Task endTransactionAsync(bool commit)
    {
        if (_transaction == null)
            return;
        try
        {
            if (commit)
                await _transaction.CommitAsync();
            else
                await _transaction.RollbackAsync();
        }
        finally
        {
            await DisposeLockStateAsync();
        }
    }
}

/// <summary>
/// SQL Server: an exclusive application lock owned by the session (application locks are per database). Session
/// ownership is safe here: SQL Server has no common transaction-pooling proxy that could move the session.
/// </summary>
internal sealed class SqlServerMigrationLock(DbProviderFactory factory, IReadOnlyList<string> connectionStrings, string resource)
    : SessionMigrationLock(factory, connectionStrings)
{
    // sp_getapplock: 0 = granted, 1 = granted after waiting, -1 = timed out (another session holds it), below = error
    private const string AcquireSql =
        "DECLARE @result int; " +
        "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session', " +
        "@LockTimeout = 0, @DbPrincipal = 'public'; " +
        "SELECT @result;";

    private const string ReleaseSql =
        "EXEC sp_releaseapplock @Resource = @resource, @LockOwner = 'Session', @DbPrincipal = 'public';";

    protected override string LockDescription => $"SQL Server application lock '{resource}'";

    protected override async Task<bool> TryAcquireAsync(DbConnection connection, CancellationToken cancelToken)
    {
        var result = Convert.ToInt32(await ExecuteScalarAsync(connection, AcquireSql, "@resource", resource, cancelToken),
            CultureInfo.InvariantCulture);
        return result switch
        {
            >= 0 => true,
            -1 => false,
            _ => throw new InvalidOperationException($"sp_getapplock returned {result}.")
        };
    }

    protected override Task ReleaseAsync(DbConnection connection, CancellationToken cancelToken) =>
        ExecuteScalarAsync(connection, ReleaseSql, "@resource", resource, cancelToken);
}

/// <summary>
/// MySQL / MariaDB: a named user-level lock, which is server-wide, so it needs no database. Pooling proxies keep the
/// session: ProxySQL disables multiplexing for a connection that calls GET_LOCK.
/// </summary>
internal sealed class MySqlMigrationLock(DbProviderFactory factory, IReadOnlyList<string> connectionStrings, string name)
    : SessionMigrationLock(factory, connectionStrings)
{
    protected override string LockDescription => $"MySQL named lock '{name}'";

    // GET_LOCK: 1 = granted, 0 = timed out (another session holds it), NULL = error
    protected override async Task<bool> TryAcquireAsync(DbConnection connection, CancellationToken cancelToken) =>
        await ExecuteScalarAsync(connection, "SELECT GET_LOCK(@name, 0)", "@name", name, cancelToken) switch
        {
            null => throw new InvalidOperationException("GET_LOCK returned NULL."),
            var result => Convert.ToInt64(result, CultureInfo.InvariantCulture) == 1
        };

    protected override Task ReleaseAsync(DbConnection connection, CancellationToken cancelToken) =>
        ExecuteScalarAsync(connection, "SELECT RELEASE_LOCK(@name)", "@name", name, cancelToken);
}
