using CommandLine;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries.AspNetCore.DatabaseCli;

/// <summary>Which database a command works on. Null values mean the application's own.</summary>
/// <param name="Type">The database engine.</param>
/// <param name="ConnectionString">The connection string.</param>
/// <param name="Schema">The schema of the tables.</param>
public record DbInfo<TDbType>(TDbType? Type, string? ConnectionString, string? Schema) where TDbType : struct, Enum;

internal interface IAcceptDataLoss
{
    [Option("accept-data-loss", HelpText = "Confirms that the data in the tables will be deleted")]
    bool AcceptDataLoss { get; set; }
}

internal interface IAcceptMigration
{
    [Option('m', "perform-migration", HelpText = "Confirms that the database may be updated to the latest version first. " +
        "Earlier versions of the application may then not work with it")]
    bool AcceptMigration { get; set; }
}

internal abstract class DatabaseVerb<TDbType> where TDbType : struct, Enum
{
    [Option("db-type", HelpText = "The database engine. The application's own database is used when it is left out")]
    public TDbType? DbType { get; set; }

    [Option("db-connection-string", HelpText = "The connection string. The application's own database is used when it is left out")]
    public string? DbConnectionString { get; set; }

    [Option("db-schema", HelpText = "The schema. The default one is used when it is left out")]
    public string? DbSchema { get; set; }

    public DbInfo<TDbType> Info => new(DbType, DbConnectionString, DbSchema);
}

[Verb("database", HelpText = "Migrates, copies, clears or fills the database")]
internal sealed class DatabaseVerb
{
}

[Verb("migrations", HelpText = "Lists, applies or prints the database migrations")]
internal sealed class MigrationsVerb
{
}

[Verb("list", HelpText = "Lists the migrations and tells which ones are applied")]
internal sealed class ListVerb<TDbType> : DatabaseVerb<TDbType> where TDbType : struct, Enum
{
}

[Verb("migrate", HelpText = "Migrates the database to the latest version, or to the one given with --name")]
internal sealed class MigrateVerb<TDbType> : DatabaseVerb<TDbType> where TDbType : struct, Enum
{
    [Option('n', "name", HelpText = "The migration to end at. Later migrations are rolled back if they are applied")]
    public string? MigrationName { get; set; }
}

[Verb("script", HelpText = "Prints the SQL that migrates from one version to another")]
internal sealed class ScriptVerb
{
    [Option('l', "last-applied-migration", HelpText = "The migration to start after. Starts with an empty database when it is left out")]
    public string? LastAppliedMigration { get; set; }

    [Option('t', "target-migration", HelpText = "The migration to end at. Ends at the latest one when it is left out")]
    public string? TargetMigration { get; set; }

    [Option('s', "script-type", HelpText = "Default, Script, Idempotent or NoTransactions")]
    public MigrationsSqlGenerationOptions ScriptType { get; set; }
}

[Verb("clear", HelpText = "Deletes every row of the application's tables. The database is updated to the latest version first")]
internal sealed class ClearVerb<TDbType> : DatabaseVerb<TDbType>, IAcceptDataLoss, IAcceptMigration where TDbType : struct, Enum
{
    public bool AcceptDataLoss { get; set; }

    public bool AcceptMigration { get; set; }
}

[Verb("populate", HelpText = "Fills the tables with random data, for development and load tests")]
internal sealed class PopulateVerb<TDbType> : DatabaseVerb<TDbType> where TDbType : struct, Enum
{
    [Option('c', "record-count", Required = true, HelpText = "The number of rows for each table. A table gets fewer when it runs out of unique values")]
    public long RecordCount { get; set; }

    [Option('u', "unique-records", Default = 10000, HelpText = "The number of different rows. Fewer make large tables quicker to build")]
    public int UniqueCount { get; set; }
}

[Verb("copy", HelpText = "Copies all data to another database, also of another engine. The target is updated to the latest version and cleared first")]
internal sealed class CopyVerb<TDbType> : IAcceptDataLoss, IAcceptMigration where TDbType : struct, Enum
{
    [Option("from-db-type", HelpText = "The database engine to copy from. The application's own database is used when it is left out")]
    public TDbType? FromDbType { get; set; }

    [Option("from-db-connection-string", HelpText = "The connection string to copy from. The application's own database is used when it is left out")]
    public string? FromDbConnectionString { get; set; }

    [Option("from-db-schema", HelpText = "The schema to copy from. The default one is used when it is left out")]
    public string? FromDbSchema { get; set; }

    [Option("to-db-type", HelpText = "The database engine to copy to. The application's own database is used when it is left out")]
    public TDbType? ToDbType { get; set; }

    [Option("to-db-connection-string", HelpText = "The connection string to copy to. The application's own database is used when it is left out")]
    public string? ToDbConnectionString { get; set; }

    [Option("to-db-schema", HelpText = "The schema to copy to. The default one is used when it is left out")]
    public string? ToDbSchema { get; set; }

    public bool AcceptDataLoss { get; set; }

    public bool AcceptMigration { get; set; }

    public DbInfo<TDbType> From => new(FromDbType, FromDbConnectionString, FromDbSchema);

    public DbInfo<TDbType> To => new(ToDbType, ToDbConnectionString, ToDbSchema);
}
