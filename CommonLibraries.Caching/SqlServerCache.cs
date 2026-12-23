using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.SqlServer;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Caching;

/// <summary>Creates the table that <c>Microsoft.Extensions.Caching.SqlServer</c> expects.</summary>
internal sealed class SqlServerCache(IDistributedCache cache, IOptions<SqlServerCacheOptions> options, ILogger<SqlServerCache> log)
    : SharedCache(cache, log)
{
    private const int ObjectExists = 2714;

    /// <inheritdoc />
    public override async Task InitializeAsync(CancellationToken cancelToken = default)
    {
        var table = $"{quote(options.Value.SchemaName!)}.{quote(options.Value.TableName!)}";
        await using var connection = new SqlConnection(options.Value.ConnectionString);
        await connection.OpenAsync(cancelToken);
        await using (var exists = new SqlCommand("SELECT OBJECT_ID(@table)", connection))
        {
            exists.Parameters.AddWithValue("@table", table);
            if (await exists.ExecuteScalarAsync(cancelToken) is not (null or DBNull))
                return;
        }
        // The case-sensitive key and the index are those of the "dotnet sql-cache" tool.
        await using var create = new SqlCommand($"""
            CREATE TABLE {table} (
                Id nvarchar(449) COLLATE SQL_Latin1_General_CP1_CS_AS NOT NULL PRIMARY KEY,
                Value varbinary(MAX) NOT NULL,
                ExpiresAtTime datetimeoffset NOT NULL,
                SlidingExpirationInSeconds bigint NULL,
                AbsoluteExpiration datetimeoffset NULL,
                INDEX Index_ExpiresAtTime NONCLUSTERED (ExpiresAtTime))
            """, connection);
        try
        {
            await create.ExecuteNonQueryAsync(cancelToken);
            log.LogInformation("The cache table {Table} was created", table);
        }
        catch (SqlException ex) when (ex.Number == ObjectExists)
        {
            // Another server created it in this moment.
        }
    }

    private static string quote(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";
}
