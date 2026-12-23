using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Pomelo.Extensions.Caching.MySql;

namespace CommonLibraries.Caching;

/// <summary>Creates the table that <c>Pomelo.Extensions.Caching.MySql</c> expects.</summary>
internal sealed class MySqlCache(IDistributedCache cache, IOptions<MySqlCacheOptions> options, ILogger<MySqlCache> log)
    : SharedCache(cache, log)
{
    /// <inheritdoc />
    public override async Task InitializeAsync(CancellationToken cancelToken = default)
    {
        await using var connection = new MySqlConnection(options.Value.ConnectionString);
        await connection.OpenAsync(cancelToken);
        // Asked first, because CREATE TABLE IF NOT EXISTS needs the right to create tables even when there is one.
        await using (var exists = new MySqlCommand(
            "SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = @database AND TABLE_NAME = @table", connection))
        {
            exists.Parameters.AddWithValue("@database", options.Value.SchemaName);
            exists.Parameters.AddWithValue("@table", options.Value.TableName);
            if (await exists.ExecuteScalarAsync(cancelToken) != null)
                return;
        }
        // The key is ASCII because some InnoDB row formats limit an index to 767 bytes, and binary to be case-sensitive.
        await using var create = new MySqlCommand($"""
            CREATE TABLE IF NOT EXISTS `{options.Value.TableName!.Replace("`", "``", StringComparison.Ordinal)}` (
                `Id` varchar(449) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
                `AbsoluteExpiration` datetime(6) DEFAULT NULL,
                `ExpiresAtTime` datetime(6) NOT NULL,
                `SlidingExpirationInSeconds` bigint DEFAULT NULL,
                `Value` longblob NOT NULL,
                PRIMARY KEY (`Id`),
                KEY `Index_ExpiresAtTime` (`ExpiresAtTime`))
            """, connection);
        await create.ExecuteNonQueryAsync(cancelToken);
        log.LogInformation("The cache table {Table} was created", options.Value.TableName);
    }
}
