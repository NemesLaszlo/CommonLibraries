using System.Diagnostics.CodeAnalysis;

namespace CommonLibraries.Caching;

/// <summary>
/// The section <c>CacheSettings</c>: which cache the application uses, and the settings of each one. Only those of the chosen type are
/// read. Changes need a restart.
/// </summary>
internal sealed class CacheSettings
{
    /// <summary>The name of the section.</summary>
    public const string Section = "CacheSettings";

    /// <summary>The cache to use; <see cref="CacheType.InMemory"/> by default.</summary>
    public CacheType Type { get; set; } = CacheType.InMemory;

    /// <summary>For <see cref="CacheType.InMemory"/>.</summary>
    public InMemoryCacheSettings InMemoryCacheSettings { get; set; } = new();

    /// <summary>For <see cref="CacheType.Redis"/>.</summary>
    public RedisCacheSettings RedisCacheSettings { get; set; } = new();

    /// <summary>For <see cref="CacheType.SqlServer"/>.</summary>
    public SqlServerCacheSettings SqlServerCacheSettings { get; set; } = new();

    /// <summary>For <see cref="CacheType.Postgres"/>.</summary>
    public PostgresCacheSettings PostgresCacheSettings { get; set; } = new();

    /// <summary>For <see cref="CacheType.MySql"/>.</summary>
    public MySqlCacheSettings MySqlCacheSettings { get; set; } = new();
}

/// <summary>Settings of the cache in the memory of the process.</summary>
internal sealed class InMemoryCacheSettings
{
    /// <summary>The most memory that the values may take, roughly, such as <c>50mb</c>. Empty by default: no limit.</summary>
    public string? MaxCacheSize { get; set; }
}

/// <summary>Settings of the cache in Redis.</summary>
internal sealed class RedisCacheSettings
{
    /// <summary>The server and its options, such as <c>localhost:6379,password=...</c>. Required.</summary>
    public string? Configuration { get; set; }

    /// <summary>Put before every key, so applications can share a server. Empty by default.</summary>
    public string? InstanceName { get; set; }
}

/// <summary>Settings of the cache in a table of SQL Server.</summary>
internal sealed class SqlServerCacheSettings
{
    private const string DefaultSchema = "dbo";

    /// <summary>The database. Required.</summary>
    public string? ConnectionString { get; set; }

    /// <summary>The schema of the table, which has to exist; <c>dbo</c> by default.</summary>
    [AllowNull]
    public string Schema { get; set => field = string.IsNullOrWhiteSpace(value) ? DefaultSchema : value; } = DefaultSchema;

    /// <summary>The table. Required.</summary>
    public string? TableName { get; set; }

    /// <summary>The time from one deletion of expired values to the next; 30 minutes by default, and at least 5 minutes.</summary>
    public TimeSpan? ExpiredItemsDeletionInterval { get; set; } = TimeSpan.FromMinutes(30);
}

/// <summary>Settings of the cache in a table of PostgreSQL.</summary>
internal sealed class PostgresCacheSettings
{
    private const string DefaultSchema = "public";

    /// <summary>The database. Required.</summary>
    public string? ConnectionString { get; set; }

    /// <summary>The schema of the table, which is created when there is none; <c>public</c> by default.</summary>
    [AllowNull]
    public string Schema { get; set => field = string.IsNullOrWhiteSpace(value) ? DefaultSchema : value; } = DefaultSchema;

    /// <summary>The table. Required.</summary>
    public string? TableName { get; set; }
}

/// <summary>Settings of the cache in a table of MySQL or MariaDB.</summary>
internal sealed class MySqlCacheSettings
{
    /// <summary>The database; the connection string has to name one. Required.</summary>
    public string? ConnectionString { get; set; }

    /// <summary>The table. Required.</summary>
    public string? TableName { get; set; }
}
