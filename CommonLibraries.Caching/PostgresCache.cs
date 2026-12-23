using Community.Microsoft.Extensions.Caching.PostgreSql;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CommonLibraries.Caching;

/// <summary>
/// Creates the table that <c>Community.Microsoft.Extensions.Caching.PostgreSql</c> expects. The package can do it too, but
/// hides every error, and always fails for a second table in the same schema.
/// </summary>
internal sealed class PostgresCache(IDistributedCache cache, IOptions<PostgreSqlCacheOptions> options, ILogger<PostgresCache> log)
    : SharedCache(cache, log)
{
    /// <inheritdoc />
    public override async Task InitializeAsync(CancellationToken cancelToken = default)
    {
        var (schema, table) = (quote(options.Value.SchemaName), $"{quote(options.Value.SchemaName)}.{quote(options.Value.TableName)}");
        await using var connection = new NpgsqlConnection(options.Value.ConnectionString);
        await connection.OpenAsync(cancelToken);
        // Asked first, because the statements below need the right to create things even when they are there.
        if (await existsAsync("SELECT to_regclass($1) IS NOT NULL", table))
            return;
        try
        {
            if (!await existsAsync("SELECT to_regnamespace($1) IS NOT NULL", schema))
                await runAsync($"CREATE SCHEMA IF NOT EXISTS {schema}");
            await runAsync($"""
                CREATE TABLE IF NOT EXISTS {table} (
                    "Id" text NOT NULL PRIMARY KEY,
                    "Value" bytea,
                    "ExpiresAtTime" timestamp with time zone,
                    "SlidingExpirationInSeconds" double precision,
                    "AbsoluteExpiration" timestamp with time zone)
                """);
            log.LogInformation("The cache table {Table} was created", table);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.DuplicateTable)
        {
            // Another server created it in this moment.
        }

        async Task<bool> existsAsync(string sql, string name)
        {
            await using var command = new NpgsqlCommand(sql, connection) { Parameters = { new NpgsqlParameter { Value = name } } };
            return await command.ExecuteScalarAsync(cancelToken) is true;
        }

        async Task runAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync(cancelToken);
        }
    }

    private static string quote(string name) => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
