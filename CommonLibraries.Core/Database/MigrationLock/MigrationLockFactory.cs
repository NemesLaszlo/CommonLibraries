using System.Data.Common;
using CommonLibraries.Core.Database.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Core.Database.MigrationLock;

/// <summary>
/// Picks the migration lock of the context's provider. The lock lives in the server's maintenance database (or, for
/// MySQL, server-wide) because the migrated database may not exist yet: EF Core creates it during the first migration.
/// </summary>
internal static class MigrationLockFactory
{
    public const string PostgresProvider = "Npgsql.EntityFrameworkCore.PostgreSQL";
    public const string SqlServerProvider = "Microsoft.EntityFrameworkCore.SqlServer";
    public const string SqliteProvider = "Microsoft.EntityFrameworkCore.Sqlite";
    public static readonly IReadOnlyCollection<string> MySqlProviders = new[] { "Pomelo.EntityFrameworkCore.MySql", "Microting.EntityFrameworkCore.MySql", "MySql.EntityFrameworkCore" };

    private const string PostgresMaintenanceDatabase = "postgres";
    private const string SqlServerMaintenanceDatabase = "master";

    /// <summary>
    /// The lock for this context, or null when it gets none: SQLite (a single-file database that is not shared between
    /// servers) or a provider without a lock implementation (logged as a warning).
    /// </summary>
    public static IMigrationLock? Create(DatabaseFacade database, ILogger logger)
    {
        var provider = database.ProviderName ?? "";
        if (provider == SqliteProvider || !database.IsRelational())
        {
            logger.LogDebug("No database migration lock is used for {Provider}", provider);
            return null;
        }
        if (provider != PostgresProvider && provider != SqlServerProvider && !MySqlProviders.Contains(provider))
        {
            logger.LogWarning("No database migration lock is available for {Provider}; migrating without one. " +
                              "Start a fresh install with a single node", provider);
            return null;
        }

        var connection = database.GetDbConnection();
        var factory = DbProviderFactories.GetFactory(connection)
                      ?? throw new InvalidOperationException($"{provider} has no ADO.NET provider factory.");
        var connectionString = database.GetConnectionString();
        if (string.IsNullOrEmpty(connectionString))
            throw new InvalidOperationException("The context has no connection string.");
        return Create(provider, factory, connectionString, connection.Database, schemaOf(database));
    }

    /// <summary>The lock for a provider, given the connection string of the migrated database.</summary>
    public static IMigrationLock Create(string provider, DbProviderFactory factory, string connectionString,
        string? database, string? schema)
    {
        var connectionStrings = ConnectionStringsFor(provider, factory, connectionString, database);
        if (provider == PostgresProvider)
            return new PostgresMigrationLock(factory, connectionStrings, MigrationLockName.KeyFor(database, schema));
        if (provider == SqlServerProvider)
            return new SqlServerMigrationLock(factory, connectionStrings, MigrationLockName.For(database, schema));
        return new MySqlMigrationLock(factory, connectionStrings, MigrationLockName.For(database, schema));
    }

    /// <summary>
    /// Where the lock session connects, in order of preference: unpooled (so closing it ends the session and frees the
    /// lock) and in the maintenance database first, then (when the user cannot connect there) in the migrated one,
    /// which then has to exist already, since EF Core also needs the maintenance database to create it. MySQL needs
    /// no database at all.
    /// </summary>
    public static IReadOnlyList<string> ConnectionStringsFor(string provider, DbProviderFactory factory,
        string connectionString, string? database)
    {
        string with(params (string key, object value)[] settings)
        {
            var builder = factory.CreateConnectionStringBuilder()
                          ?? throw new InvalidOperationException($"{provider} has no connection string builder.");
            builder.ConnectionString = connectionString;
            foreach (var (key, value) in settings)
                builder[key] = value;
            return builder.ConnectionString;
        }

        IReadOnlyList<string> maintenanceThenMigrated(string maintenanceDatabase, Func<string, string> forDatabase) =>
            new[] { maintenanceDatabase, database }
                .Where(d => !string.IsNullOrEmpty(d))
                .Distinct(StringComparer.Ordinal)
                .Select(d => forDatabase(d!))
                .ToList();

        if (provider == PostgresProvider)
            return maintenanceThenMigrated(PostgresMaintenanceDatabase,
                d => with(("Database", d), ("Pooling", false), ("Multiplexing", false)));
        if (provider == SqlServerProvider)
            return maintenanceThenMigrated(SqlServerMaintenanceDatabase, d => d == SqlServerMaintenanceDatabase
                ? with(("Initial Catalog", d), ("AttachDBFilename", ""), ("Pooling", false))
                : with(("Initial Catalog", d), ("Pooling", false)));
        if (MySqlProviders.Contains(provider))
            return new[] { with(("Database", ""), ("Pooling", false)) };
        throw new NotSupportedException($"No database migration lock is available for {provider}.");
    }

    private static string? schemaOf(DatabaseFacade database) =>
        database.GetService<IDbContextOptions>().FindExtension<SchemaDbContextOptionsExtension>()?.Schema;
}
