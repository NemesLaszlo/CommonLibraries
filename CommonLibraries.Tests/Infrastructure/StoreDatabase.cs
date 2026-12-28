using CommonLibraries.AspNetCore.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A database of its own for <see cref="StoreDb"/>, on any engine.</summary>
internal sealed class StoreDatabase(DatabaseEngine engine, string? schema = null) : IAsyncDisposable
{
    public static readonly AppDbFactory<StoreDb> Factory = new AppDbFactory<StoreDb>()
        .AddEngine<SqliteStoreDb>(InternalDbType.Sqlite, (options, database) => use(options, DatabaseEngine.Sqlite, database))
        .AddEngine<PostgresStoreDb>(InternalDbType.Postgres, (options, database) => use(options, DatabaseEngine.Postgres, database))
        .AddEngine<SqlServerStoreDb>(InternalDbType.MsSql, (options, database) => use(options, DatabaseEngine.SqlServer, database))
        .AddEngine<MySqlStoreDb>(InternalDbType.MySql, (options, database) => use(options, DatabaseEngine.MySql, database));

    private readonly EngineDatabase _database = new(engine, inFile: true);

    public DatabaseConnection Connection => new(typeOf(engine), _database.ConnectionString, schema);

    public IConfiguration Settings => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:InternalDbType"] = Connection.Type.ToString(),
        ["ConnectionStrings:InternalDb"] = Connection.ConnectionString,
        ["ConnectionStrings:Schema"] = schema
    }).Build();

    public static async Task<StoreDatabase> CreateAsync(DatabaseEngine engine)
    {
        EngineDatabase.NeedServer(engine);
        var database = new StoreDatabase(engine);
        await using var db = database.Open();
        await db.Database.MigrateAsync();
        return database;
    }

    public StoreDb Open() => Factory.Create(Connection);

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private static InternalDbType typeOf(DatabaseEngine engine) => engine switch
    {
        DatabaseEngine.Postgres => InternalDbType.Postgres,
        DatabaseEngine.SqlServer => InternalDbType.MsSql,
        DatabaseEngine.MySql => InternalDbType.MySql,
        _ => InternalDbType.Sqlite
    };

    private static void use(DbContextOptionsBuilder options, DatabaseEngine engine, DatabaseConnection database)
    {
        EngineDatabase.Configure(options, engine, database.ConnectionString);
        // There is no snapshot of the model to compare with.
        options.ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning));
    }
}
