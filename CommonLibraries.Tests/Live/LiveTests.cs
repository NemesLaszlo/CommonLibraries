using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.Core.Database.MigrationLock;
using CommonLibraries.Tests.AspNetCore;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;

namespace CommonLibraries.Tests.Live;

/// <summary>Tests on real servers. compose.yaml in this project starts them and tells how to run these tests.</summary>
[Category("Live")]
[Parallelizable(ParallelScope.All)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class LiveTests
{
    internal const string Postgres = "Host=127.0.0.1;Port=25432;Username=postgres;Password=CommonLibs_1;Database=";
    internal const string SqlServer = "Server=127.0.0.1,21433;User Id=sa;Password=CommonLibs_1;TrustServerCertificate=true;Database=";
    internal const string MySql = "Server=127.0.0.1;Port=23306;User ID=root;Password=CommonLibs_1;Database=";

    private readonly string _database = $"test_{Guid.NewGuid():N}";

    [OneTimeSetUp]
    public static void NeedServers()
    {
        if (Environment.GetEnvironmentVariable("COMMONLIBRARIES_LIVE_TESTS") != "1")
            Assert.Ignore("Set COMMONLIBRARIES_LIVE_TESTS=1 to run the tests that need real servers.");
    }

    [TearDown]
    public async Task DropDatabases()
    {
        foreach (var engine in new[] { DatabaseEngine.Postgres, DatabaseEngine.SqlServer })
        {
            await using var db = new LibraryDbContext(options(engine));
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Test]
    public async Task Servers_that_start_together_migrate_once([Values(DatabaseEngine.Postgres, DatabaseEngine.SqlServer)] DatabaseEngine engine)
    {
        using var log = new TestLog();
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
        {
            await using var db = new LibraryDbContext(options(engine));
            await db.Database.MigrateWithLockAsync(log);
        })));
        await using var migrated = new LibraryDbContext(options(engine));
        Assert.That((await migrated.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(2));
        Assert.That(log.Text, Does.Contain("Another node is migrating").And.Not.Contain("Warning"));
    }

    [Test]
    public async Task One_set_of_migrations_serves_several_schemas([Values(DatabaseEngine.Postgres, DatabaseEngine.SqlServer)] DatabaseEngine engine)
    {
        foreach (var schema in new[] { "first", "second" })
        {
            await using var db = new LibraryDbContext(options(engine, schema));
            await db.Database.MigrateWithLockAsync(NullLogger.Instance);
            await db.Populate(20, 5, NullLogger.Instance);
        }
        await using (var second = new LibraryDbContext(options(engine, "second")))
            await second.Loans.ExecuteDeleteAsync();
        await using var first = new LibraryDbContext(options(engine, "first"));
        Assert.That(await first.Loans.CountAsync(), Is.EqualTo(20));
        await first.Database.MigrateAsync("0");
        Assert.That(await tablesIn(first, "second"), Is.GreaterThanOrEqualTo(4));
        Assert.That(await tablesIn(first, "first"), Is.LessThanOrEqualTo(1), "only the history can be left");
    }

    [Test]
    public async Task A_schema_is_not_a_pending_model_change([Values(null, "app")] string? schema)
    {
        var builder = new DbContextOptionsBuilder<NotesDbContext>().UseNpgsql(Postgres + _database);
        await using var db = new NotesDbContext((DbContextOptions<NotesDbContext>)builder.UseSchema(schema).Options);
        await db.Database.MigrateAsync();
        db.Notes.Add(new Note { Text = "works" });
        await db.SaveChangesAsync();
        Assert.That(await tablesIn(db, schema ?? "public"), Is.GreaterThanOrEqualTo(1));
    }

    [Test]
    public async Task Data_can_move_to_another_engine([Values] bool toSqlServer)
    {
        var (from, to) = toSqlServer ? (DatabaseEngine.Postgres, DatabaseEngine.SqlServer) : (DatabaseEngine.SqlServer, DatabaseEngine.Postgres);
        await using var source = new LibraryDbContext(options(from));
        await source.Database.MigrateAsync();
        await source.Populate(1200, 50, NullLogger.Instance);
        using var log = new TestLog();
        await using var services = new ServiceCollection().AddLogging(b => b.AddProvider(log)).BuildServiceProvider();
        var command = CliHelper.Parse(["database", "copy", "--to-db-type", $"{to}", "--accept-data-loss"],
            o => o.AddDatabaseCliOptions<DatabaseEngine>((info, _) => new LibraryDbContext(options(info.Type ?? from))));
        Assert.That(await command.CliAction!(services), Is.Zero, log.Text);
        await using var target = new LibraryDbContext(options(to));
        Assert.That(await booksOf(target), Is.EqualTo(await booksOf(source)));
        Assert.That(await target.Loans.CountAsync(), Is.EqualTo(1200));

        static async Task<string> booksOf(LibraryDbContext db) =>
            string.Join("\n", (await db.Books.AsNoTracking().ToArrayAsync()).OrderBy(b => b.Id)
                .Select(b => $"{b.Id} {b.Isbn} {b.AuthorId} {b.Genre} {b.Price} {b.Pages} {b.Published:s}"));
    }

    [TestCase(null, null)]
    [TestCase("app", "app")]
    [TestCase(null, "app")]
    [TestCase("app", null)]
    public async Task New_rows_get_free_numbers_after_a_copy(string? fromSchema, string? toSchema)
    {
        var other = _database + "_copy";
        await using var source = notes(_database, fromSchema);
        await fill(source);
        await using var target = notes(other, toSchema);
        try
        {
            using var log = new TestLog();
            Assert.That(await copy(log, to => to ? notes(other, toSchema) : notes(_database, fromSchema)), Is.Zero, log.Text);
            Assert.That(await numberOfNewNote(target), Is.EqualTo(71));
        }
        finally
        {
            await target.Database.EnsureDeletedAsync();
        }
    }

    [Test]
    public async Task Data_can_move_to_another_schema_of_the_same_database()
    {
        await using var source = notes(_database, null);
        await fill(source);
        using var log = new TestLog();
        Assert.That(await copy(log, to => notes(_database, to ? "app" : null)), Is.Zero, log.Text);
        await using var target = notes(_database, "app");
        Assert.That(await numberOfNewNote(target), Is.EqualTo(71));
        Assert.That(await numberOfNewNote(source), Is.LessThan(70), "the source keeps its own sequence");
    }

    [Test]
    public async Task One_database_is_recognised_under_two_names([Values(DatabaseEngine.Postgres, DatabaseEngine.SqlServer)] DatabaseEngine engine)
    {
        await using var db = new LibraryDbContext(options(engine, "app"));
        await db.Database.MigrateAsync();
        db.Authors.Add(new Author { Name = "Ada" });
        await db.SaveChangesAsync();
        AppDbContext open(bool other)
        {
            if (!other)
                return new LibraryDbContext(options(engine, "app"));
            var builder = new DbContextOptionsBuilder<LibraryDbContext>();
            if (engine == DatabaseEngine.Postgres)
                builder.UseNpgsql(Postgres.Replace("127.0.0.1", "localhost") + _database).UseSchema("app");
            else
                builder.UseSqlServer(SqlServer.Replace("127.0.0.1", "tcp:127.0.0.1") + _database.ToUpperInvariant()).UseSchema("APP");
            LibraryDbContext.Configure(builder);
            return new LibraryDbContext(builder.Options);
        }
        using var log = new TestLog();
        Assert.That(await copy(log, open), Is.EqualTo(2));
        Assert.That(log.Text, Does.Contain("the same database"));
        Assert.That(await db.Authors.CountAsync(), Is.EqualTo(1));
    }

    private static NotesDbContext notes(string database, string? schema) => new((DbContextOptions<NotesDbContext>)
        new DbContextOptionsBuilder<NotesDbContext>().UseNpgsql(Postgres + database).UseSchema(schema).Options);

    private static async Task fill(NotesDbContext db)
    {
        await db.Database.MigrateAsync();
        db.Notes.AddRange(new Note { Text = "a" }, new Note { Id = 70, Text = "b" });
        await db.SaveChangesAsync();
    }

    private static async Task<int> numberOfNewNote(NotesDbContext db)
    {
        var note = new Note { Text = "new" };
        db.Notes.Add(note);
        await db.SaveChangesAsync();
        return note.Id;
    }

    private static async Task<int> copy(TestLog log, Func<bool, AppDbContext> open)
    {
        await using var services = new ServiceCollection().AddLogging(b => b.AddProvider(log)).BuildServiceProvider();
        var command = CliHelper.Parse(["database", "copy", "--to-db-connection-string", "target", "--accept-data-loss"],
            o => o.AddDatabaseCliOptions<DatabaseEngine>((info, _) => open(info.ConnectionString != null)));
        return await command.CliAction!(services);
    }

    private sealed class Shift
    {
        public int Id { get; set; }

        public DateTime Local { get; set; }

        public DateTime Universal { get; set; }
    }

    private sealed class ShiftDbContext(DbContextOptions<ShiftDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Shift>().Property(s => s.Local).HasColumnType("timestamp without time zone");
            base.OnModelCreating(modelBuilder);
        }
    }

    [Test]
    public async Task Populate_fits_both_kinds_of_PostgreSQL_times()
    {
        await using var db = new ShiftDbContext(new DbContextOptionsBuilder<ShiftDbContext>().UseNpgsql(Postgres + _database).Options);
        await db.Database.EnsureCreatedAsync();
        await db.Populate(5, 5, NullLogger.Instance);
        Assert.That(await db.Set<Shift>().CountAsync(), Is.EqualTo(5));
    }

    [Test]
    public async Task The_MySql_lock_has_one_owner()
    {
        IMigrationLock create(string database) => MigrationLockFactory.Create("Pomelo.EntityFrameworkCore.MySql", MySqlConnectorFactory.Instance,
            MySql + database, database, null);
        await using var first = create(_database);
        await using var second = create(_database);
        await using var other = create("another");
        foreach (var each in new[] { first, second, other })
            await each.OpenAsync(CancellationToken.None);
        Assert.That(await first.TryAcquireAsync(CancellationToken.None), Is.True);
        Assert.That(await second.TryAcquireAsync(CancellationToken.None), Is.False);
        Assert.That(await other.TryAcquireAsync(CancellationToken.None), Is.True);
        await first.ReleaseAsync(CancellationToken.None);
        Assert.That(await second.TryAcquireAsync(CancellationToken.None), Is.True);
    }

    [Test]
    public async Task A_lock_that_stays_taken_does_not_stop_the_start()
    {
        await using var holder = MigrationLockFactory.Create("Npgsql.EntityFrameworkCore.PostgreSQL", Npgsql.NpgsqlFactory.Instance,
            Postgres + _database, _database, null);
        await holder.OpenAsync(CancellationToken.None);
        await holder.TryAcquireAsync(CancellationToken.None);
        using var log = new TestLog();
        await using var db = new LibraryDbContext(options(DatabaseEngine.Postgres));
        await db.Database.MigrateWithLockAsync(log, TimeSpan.FromSeconds(1));
        Assert.That(log.Text, Does.Contain("is still held by another node"));
        Assert.That((await db.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(2));
    }

    [TestCase("Redis", "Configuration", "127.0.0.1:26379")]
    [TestCase("Postgres", "ConnectionString", Postgres + "postgres")]
    [TestCase("SqlServer", "ConnectionString", SqlServer + "tempdb")]
    [TestCase("MySql", "ConnectionString", MySql + "cache")]
    public async Task Every_shared_cache_works_the_same(string type, string setting, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CacheSettings:Type"] = type,
            [$"CacheSettings:{type}CacheSettings:{setting}"] = value,
            [$"CacheSettings:{type}CacheSettings:TableName"] = _database,
            [$"CacheSettings:{type}CacheSettings:InstanceName"] = _database
        }).Build();
        var services = new ServiceCollection().AddLogging();
        services.Common().Cache.AddCache(configuration);
        await using var provider = services.BuildServiceProvider();
        await CacheChecks.CheckAsync(provider.GetRequiredService<ICache>());
    }

    private DbContextOptions<LibraryDbContext> options(DatabaseEngine engine, string? schema = null)
    {
        var builder = new DbContextOptionsBuilder<LibraryDbContext>();
        if (engine == DatabaseEngine.Postgres)
            builder.UseNpgsql(Postgres + _database);
        else
            builder.UseSqlServer(SqlServer + _database);
        builder.UseSchema(schema);
        LibraryDbContext.Configure(builder);
        return builder.Options;
    }

    private static async Task<int> tablesIn(DbContext db, string schema) => await db.Database
        .SqlQuery<int>($"SELECT CAST(COUNT(*) AS int) AS \"Value\" FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = {schema}").SingleAsync();
}
