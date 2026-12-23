using System.Data.Common;

namespace CommonLibraries.Core.Database.MigrationLock;

/// <summary>
/// The shared part of the provider locks: a dedicated, unpooled connection that holds the lock (session- or
/// transaction-scoped, per provider). It is unpooled so that disposing it really ends the session, which frees the
/// lock even when the release failed.
/// </summary>
internal abstract class SessionMigrationLock : IMigrationLock
{
    private readonly DbProviderFactory _factory;
    private readonly IReadOnlyList<string> _connectionStrings;
    private DbConnection? _connection;
    private string _lockedIn = "";

    /// <param name="factory">The provider's ADO.NET factory.</param>
    /// <param name="connectionStrings">
    /// Where the lock can be held, in order of preference. The first one that opens is used. Every node of an install
    /// shares the configuration, so they all pick the same one.
    /// </param>
    protected SessionMigrationLock(DbProviderFactory factory, IReadOnlyList<string> connectionStrings)
    {
        _factory = factory;
        _connectionStrings = connectionStrings;
    }

    protected abstract string LockDescription { get; }

    public string Description => string.IsNullOrEmpty(_lockedIn) ? LockDescription : $"{LockDescription} in {_lockedIn}";

    public async Task OpenAsync(CancellationToken cancelToken)
    {
        var failures = new List<Exception>();
        foreach (var connectionString in _connectionStrings)
        {
            var connection = _factory.CreateConnection()
                             ?? throw new InvalidOperationException($"{_factory.GetType().Name} cannot create connections.");
            connection.ConnectionString = connectionString;
            try
            {
                await connection.OpenAsync(cancelToken);
                _connection = connection;
                _lockedIn = string.IsNullOrEmpty(connection.Database) ? "the server" : $"database '{connection.Database}'";
                return;
            }
            catch (Exception ex) when (!cancelToken.IsCancellationRequested)
            {
                failures.Add(ex);
                await connection.DisposeAsync();
            }
        }
        throw new AggregateException("No connection for the database migration lock could be opened.", failures);
    }

    public Task<bool> TryAcquireAsync(CancellationToken cancelToken) => TryAcquireAsync(Connection, cancelToken);

    public Task ReleaseAsync(CancellationToken cancelToken) => ReleaseAsync(Connection, cancelToken);

    protected abstract Task<bool> TryAcquireAsync(DbConnection connection, CancellationToken cancelToken);

    protected abstract Task ReleaseAsync(DbConnection connection, CancellationToken cancelToken);

    protected static async Task<object?> ExecuteScalarAsync(DbConnection connection, string sql, string parameterName,
        object parameterValue, CancellationToken cancelToken, DbTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        var parameter = command.CreateParameter();
        parameter.ParameterName = parameterName;
        parameter.Value = parameterValue;
        command.Parameters.Add(parameter);
        var result = await command.ExecuteScalarAsync(cancelToken);
        return result is DBNull ? null : result;
    }

    private DbConnection Connection =>
        _connection ?? throw new InvalidOperationException("The migration lock connection is not open.");

    /// <summary>Frees what a provider lock keeps besides the connection, before the connection is closed.</summary>
    protected virtual ValueTask DisposeLockStateAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await DisposeLockStateAsync();
        if (_connection != null)
            await _connection.DisposeAsync();
        _connection = null;
        GC.SuppressFinalize(this);
    }
}
