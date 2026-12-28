namespace CommonLibraries.AspNetCore.Database;

/// <summary>The database engines, as in the setting <c>ConnectionStrings:InternalDbType</c>.</summary>
public enum InternalDbType
{
    /// <summary>A file, for a single server. The default.</summary>
    Sqlite,

    /// <summary>Microsoft SQL Server and Azure SQL.</summary>
    MsSql,

    /// <summary>PostgreSQL.</summary>
    Postgres,

    /// <summary>MySQL.</summary>
    MySql
}
