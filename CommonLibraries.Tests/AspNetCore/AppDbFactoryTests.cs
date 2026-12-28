using CommonLibraries.AspNetCore.Database;
using CommonLibraries.AspNetCore.DatabaseCli;
using CommonLibraries.AspNetCore.HostedJobs.Runs;
using CommonLibraries.Core.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.AspNetCore;

/// <summary>What the settings of the database say. Nothing here connects to a server.</summary>
public class AppDbFactoryTests
{
    private const string Type = "ConnectionStrings:InternalDbType";
    private const string Connection = "ConnectionStrings:InternalDb";
    private const string Schema = "ConnectionStrings:Schema";
    private const string Quotes = "A password with a semicolon or an equals sign needs quotes around it.";

    [TestCase(null, null, null, "Sqlite", "Data Source=database.db")]
    [TestCase("sqlite", "Data Source=shop.db", null, "Sqlite", "Data Source=shop.db")]
    [TestCase("Postgres", "Host=db;Database=shop", "sales", "Postgres", "Host=db;Database=shop")]
    [TestCase("MsSql", "Server=db;Database=shop", "sales", "MsSql", "Server=db;Database=shop")]
    [TestCase("MySql", "Server=db;Database=shop", null, "MySql", "Server=db;Database=shop")]
    public void The_settings_name_the_database(string? type, string? connectionString, string? schema,
        string expectedType, string expectedConnection)
    {
        var settings = read(type, connectionString, schema);
        var database = StoreDatabase.Factory.ReadSettings(settings);
        Assert.That(settings.Problems, Is.Empty);
        Assert.That((database.Type.ToString(), database.ConnectionString, database.Schema),
            Is.EqualTo((expectedType, expectedConnection, schema)));
    }

    [TestCase("Oracle", null, null, $"{Type} is \"Oracle\", but it has to be one of Sqlite, MsSql, Postgres, MySql.")]
    [TestCase("Postgres", null, null, $"{Type} is \"Postgres\", but {Connection} is empty.")]
    [TestCase("Sqlite", null, "sales", $"{Type} is \"Sqlite\", which has no schemas, but {Schema} is set.")]
    [TestCase("MySql", "Server=db", "sales", $"{Type} is \"MySql\", which has no schemas, but {Schema} is set.")]
    [TestCase("MsSql", "Data Source=database.db", null, $"{Type} is \"MsSql\", but {Connection} still names a file of SQLite.")]
    [TestCase("MySql", "Data Source=database.db", null, $"{Type} is \"MySql\", but {Connection} still names a file of SQLite.")]
    [TestCase("Postgres", "Data Source=database.db", null,
        $"{Type} is \"Postgres\", but {Connection} is no connection string for it. {Quotes}")]
    [TestCase("Sqlite", "Host=db", null, $"{Type} is \"Sqlite\", but {Connection} is no connection string for it. {Quotes}")]
    [TestCase("MsSql", "Server=db;Password=begin;secret=end", null,
        $"{Type} is \"MsSql\", but {Connection} is no connection string for it. {Quotes}")]
    public void A_mistake_is_found_before_anything_connects(string type, string? connectionString, string? schema, string problem)
    {
        var settings = read(type, connectionString, schema);
        StoreDatabase.Factory.ReadSettings(settings);
        Assert.That(settings.Problems, Is.EqualTo([problem]));
    }

    [Test]
    public void The_version_of_MySQL_has_to_be_one()
    {
        var settings = read("MySql", "Server=db", null, "eight");
        StoreDatabase.Factory.ReadSettings(settings);
        Assert.That(settings.Problems, Is.EqualTo(["ConnectionStrings:MySqlServerVersion has to be a version, such as 8.4.0."]));
        Assert.That(StoreDatabase.Factory.ReadSettings(read("MySql", "Server=db", null, "9.7.1")).MySqlServerVersion, Is.EqualTo("9.7.1"));
    }

    [Test]
    public void An_engine_that_the_application_does_not_have_is_refused()
    {
        var factory = new AppDbFactory<StoreDb>()
            .AddEngine<SqliteStoreDb>(InternalDbType.Sqlite, (options, database) => options.UseSqlite(database.ConnectionString));
        var settings = read("Postgres", "Host=db", null);
        factory.ReadSettings(settings);
        Assert.That(settings.Problems, Is.EqualTo([$"{Type} is \"Postgres\", but this application can only use Sqlite."]));
        Assert.That(() => factory.Create(new DatabaseConnection(InternalDbType.Postgres, "Host=db")), Throws.TypeOf<NotSupportedException>());
    }

    [Test]
    public void Wrong_settings_stop_the_registration() =>
        Assert.That(() => new ServiceCollection().Common().AddDatabase(configuration("Postgres", null, "sales"), StoreDatabase.Factory),
            Throws.InvalidOperationException.With.Message.Contains("ConnectionStrings:InternalDb is empty."));

    [TestCase("Postgres", "Host=db;Port=5433;Database=shop;Password=secret", "tcp://db:5433", "shop")]
    [TestCase("MsSql", "Server=db;Database=shop;Password=secret", "db", "shop")]
    [TestCase("MySql", "Server=db;Database=shop;Password=secret", "db", "shop")]
    [TestCase("Sqlite", "Data Source=shop.db", "shop.db", "")]
    public void The_log_gets_the_server_and_no_login(string type, string connectionString, string server, string name)
    {
        var services = new ServiceCollection();
        var info = services.Common().AddDatabase(configuration(type, connectionString, null), StoreDatabase.Factory);
        Assert.That((info.Type.ToString(), info.Server, info.Name), Is.EqualTo((type, server, name)));
        using var provider = services.BuildServiceProvider();
        Assert.That(provider.GetRequiredService<DatabaseConnection>().ToString(), Is.EqualTo(type));
    }

    [Test]
    public void A_command_uses_the_own_database_or_the_one_it_names()
    {
        var services = new ServiceCollection();
        services.Common().AddDatabase(configuration("Postgres", "Host=own;Database=own", "sales"), StoreDatabase.Factory);
        using var provider = services.BuildServiceProvider();
        Assert.Multiple(() =>
        {
            Assert.That(open(null, null, null), Is.EqualTo((nameof(PostgresStoreDb), "own", "sales")));
            Assert.That(open(InternalDbType.Postgres, null, "other"), Is.EqualTo((nameof(PostgresStoreDb), "own", "other")));
            Assert.That(open(null, "Host=b;Database=b", null), Is.EqualTo((nameof(PostgresStoreDb), "b", (string?)null)));
            Assert.That(open(InternalDbType.MySql, "Server=b;Database=b", null), Is.EqualTo((nameof(MySqlStoreDb), "b", (string?)null)));
            Assert.That(() => open(InternalDbType.MySql, null, null),
                Throws.InvalidOperationException.With.Message.Contains("Give a connection string for MySql too."));
        });

        (string, string, string?) open(InternalDbType? type, string? connectionString, string? schema)
        {
            using var db = StoreDatabase.Factory.CreateForCommand(new DbInfo<InternalDbType>(type, connectionString, schema), provider);
            return (db.GetType().Name, db.Database.GetDbConnection().Database, db.Schema);
        }
    }

    private static SettingsReader read(string? type, string? connectionString, string? schema, string? version = null) =>
        new(configuration(type, connectionString, schema, version));

    private static IConfiguration configuration(string? type, string? connectionString, string? schema, string? version = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:InternalDbType"] = type,
            ["ConnectionStrings:InternalDb"] = connectionString,
            ["ConnectionStrings:Schema"] = schema,
            ["ConnectionStrings:MySqlServerVersion"] = version
        }).Build();
}

[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class AppDatabaseTests(DatabaseEngine engine)
{
    [Test]
    public async Task Servers_that_start_together_make_the_database_once()
    {
        EngineDatabase.NeedServer(engine);
        var hasSchemas = engine is DatabaseEngine.Postgres or DatabaseEngine.SqlServer;
        await using var database = new StoreDatabase(engine, hasSchemas ? "sales" : null);
        using var log = new TestLog();
        await using var one = await startAsync(database, log);
        await using var two = await startAsync(database, log);
        await Task.WhenAll(one.Common().MigrateDatabaseAsync<StoreDb>(), two.Common().MigrateDatabaseAsync<StoreDb>());

        await using var scope = one.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreDb>();
        db.JobRuns.Add(new JobRun { Job = "first" });
        await db.SaveChangesAsync();
        Assert.That(await db.Database.GetAppliedMigrationsAsync(), Is.EqualTo(["20260101000000_JobRuns"]));

        db.ChangeTracker.Clear();
        db.JobRuns.Add(new JobRun { Job = "first" });
        Assert.That(await db.TrySaveUniqueAsync(), Is.False);
        Assert.That(log.Text, Does.Not.Contain("Error: ").And.Not.Contain("Warning: "), "a row that is there already is no error");
    }

    [Test]
    public async Task A_server_that_is_away_fails_without_a_warning_about_the_lock()
    {
        if (engine == DatabaseEngine.Sqlite)
            Assert.Ignore("There is no server.");
        var connectionString = engine switch
        {
            DatabaseEngine.Postgres => "Host=127.0.0.1;Port=1;Timeout=2;Database=shop",
            DatabaseEngine.MySql => "Server=127.0.0.1;Port=1;ConnectionTimeout=2;Database=shop",
            _ => "Server=127.0.0.1,1;Connect Timeout=2;Database=shop;ConnectRetryCount=0"
        };
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:InternalDbType"] = engine == DatabaseEngine.SqlServer ? "MsSql" : engine.ToString(),
            ["ConnectionStrings:InternalDb"] = connectionString
        }).Build();
        using var log = new TestLog();
        await using var app = await TestApp.StartAsync(
            b => b.Services.Common().AddDatabase(settings, StoreDatabase.Factory), _ => { }, log: log);
        Assert.That(() => app.Common().MigrateDatabaseAsync<StoreDb>(), Throws.Exception);
        Assert.That(log.Text, Does.Not.Contain("lock"));
    }

    private static Task<WebApplication> startAsync(StoreDatabase database, TestLog log) =>
        TestApp.StartAsync(b => b.Services.Common().AddDatabase(database.Settings, StoreDatabase.Factory), _ => { }, log: log);
}
