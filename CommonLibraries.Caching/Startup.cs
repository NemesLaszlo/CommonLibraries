using CommonLibraries.Caching;
using CommonLibraries.Core.Helpers;
using Community.Microsoft.Extensions.Caching.PostgreSql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace CommonLibraries;

/// <summary>Registers an <see cref="ICache"/> that several servers can share.</summary>
public static class CacheServicesBuilderExtensions
{
    /// <summary>
    /// Registers the cache that the section <c>CacheSettings</c> names in <c>Type</c>, with the settings of that type; the
    /// memory cache when there is none.
    /// </summary>
    /// <returns>The type that was registered.</returns>
    /// <exception cref="InvalidOperationException">A setting of the chosen type is missing.</exception>
    public static CacheType AddCache(this CacheServicesBuilder builder, IConfiguration configuration)
    {
        var root = configuration.GetSection(CacheSettings.Section);
        var type = root.GetValue<CacheType?>(nameof(CacheSettings.Type)) ?? CacheType.InMemory;
        switch (type)
        {
            case CacheType.None:
                builder.AddNoCache();
                break;
            case CacheType.InMemory:
                var maxSize = read<InMemoryCacheSettings>(nameof(CacheSettings.InMemoryCacheSettings)).MaxCacheSize;
                builder.AddMemoryCache(string.IsNullOrWhiteSpace(maxSize) ? null : SizeHelper.GetSize(maxSize));
                break;
            case CacheType.Redis:
                var redis = read<RedisCacheSettings>(nameof(CacheSettings.RedisCacheSettings));
                builder.AddRedis(required(redis.Configuration, nameof(redis.Configuration)), redis.InstanceName);
                break;
            case CacheType.SqlServer:
                var sqlServer = read<SqlServerCacheSettings>(nameof(CacheSettings.SqlServerCacheSettings));
                builder.AddSqlServer(required(sqlServer.ConnectionString, nameof(sqlServer.ConnectionString)), sqlServer.Schema,
                    required(sqlServer.TableName, nameof(sqlServer.TableName)), sqlServer.ExpiredItemsDeletionInterval);
                break;
            case CacheType.Postgres:
                var postgres = read<PostgresCacheSettings>(nameof(CacheSettings.PostgresCacheSettings));
                builder.AddPostgres(required(postgres.ConnectionString, nameof(postgres.ConnectionString)), postgres.Schema,
                    required(postgres.TableName, nameof(postgres.TableName)));
                break;
            case CacheType.MySql:
                var mySql = read<MySqlCacheSettings>(nameof(CacheSettings.MySqlCacheSettings));
                builder.AddMySql(required(mySql.ConnectionString, nameof(mySql.ConnectionString)), required(mySql.TableName, nameof(mySql.TableName)));
                break;
            default:
                throw new InvalidOperationException($"CacheSettings:Type has an unknown value: {type}.");
        }
        return type;

        // Only the chosen cache, so a mistake in the settings of another one does not stop the start.
        T read<T>(string section) where T : new() => root.GetSection(section).Get<T>() ?? new T();

        string required(string? value, string name) => value is { Length: > 0 }
            ? value
            : throw new InvalidOperationException($"The setting {root.Path}:{type}CacheSettings:{name} is missing.");
    }

    /// <summary>Keeps values in Redis.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="configuration">The server and its options, such as <c>localhost:6379,password=...</c>.</param>
    /// <param name="instanceName">Put before every key, so applications can share a server.</param>
    public static void AddRedis(this CacheServicesBuilder builder, string configuration, string? instanceName = null)
    {
        builder.Services.AddStackExchangeRedisCache(options =>
        {
            options.Configuration = configuration;
            options.InstanceName = instanceName;
        });
        builder.Services.AddTransient<ICache, SharedCache>();
    }

    /// <summary>Keeps values in a table of SQL Server, which <see cref="ICache.InitializeAsync"/> creates. The schema has to exist.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionString">The database.</param>
    /// <param name="schema">The schema of the table.</param>
    /// <param name="tableName">The table.</param>
    /// <param name="deleteLoopInterval">How often expired values are deleted: half an hour when null, at least 5 minutes.</param>
    public static void AddSqlServer(this CacheServicesBuilder builder, string connectionString, string schema, string tableName,
        TimeSpan? deleteLoopInterval = null)
    {
        builder.Services.AddDistributedSqlServerCache(options =>
        {
            options.ConnectionString = connectionString;
            options.SchemaName = schema;
            options.TableName = tableName;
            options.ExpiredItemsDeletionInterval = deleteLoopInterval;
        });
        builder.Services.AddTransient<ICache, SqlServerCache>();
    }

    /// <summary>Keeps values in a table of PostgreSQL, which <see cref="ICache.InitializeAsync"/> creates with its schema.</summary>
    public static void AddPostgres(this CacheServicesBuilder builder, string connectionString, string schema, string tableName)
    {
        builder.Services.AddDistributedPostgreSqlCache(options =>
        {
            options.ConnectionString = connectionString;
            options.SchemaName = schema;
            options.TableName = tableName;
            options.CreateInfrastructure = false;
        });
        builder.Services.AddTransient<ICache, PostgresCache>();
    }

    /// <summary>Keeps values in a table of MySQL or MariaDB, which <see cref="ICache.InitializeAsync"/> creates.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionString">The database; it has to name one.</param>
    /// <param name="tableName">The table.</param>
    public static void AddMySql(this CacheServicesBuilder builder, string connectionString, string tableName)
    {
        // The statements of the cache use variables.
        var connection = new MySqlConnectionStringBuilder(connectionString) { AllowUserVariables = true };
        if (string.IsNullOrEmpty(connection.Database))
            throw new ArgumentException("The connection string does not name a database.", nameof(connectionString));
        builder.Services.AddDistributedMySqlCache(options =>
        {
            options.ConnectionString = connection.ConnectionString;
            options.SchemaName = connection.Database;
            options.TableName = tableName;
        });
        builder.Services.AddTransient<ICache, MySqlCache>();
    }
}
