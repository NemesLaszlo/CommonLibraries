namespace CommonLibraries.Caching;

/// <summary>Where the cache keeps its values.</summary>
public enum CacheType
{
    /// <summary>In the memory of the process.</summary>
    InMemory,

    /// <summary>Nowhere: every value is created again.</summary>
    None,

    /// <summary>In Redis, or a server that speaks its protocol.</summary>
    Redis,

    /// <summary>In a table of SQL Server.</summary>
    SqlServer,

    /// <summary>In a table of PostgreSQL.</summary>
    Postgres,

    /// <summary>In a table of MySQL or MariaDB.</summary>
    MySql
}
