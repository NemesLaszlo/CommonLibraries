using System.Text.Json;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonLibraries.Tests.Administration.Database;

/// <summary>The tables on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class AdministrationTablesTests(DatabaseEngine engine)
{
    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private AdministrationDatabase _database = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        _database = new AdministrationDatabase(engine);
        await _database.MigrateAsync();
    }

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task The_longest_values_fit_and_come_back_as_they_were()
    {
        object[] rows = [.. fullRows(), new AuditEntry { At = noon, Kind = "Least", Server = "web" }, leastError()];
        await _database.AddAsync(rows);
        Assert.That(await contentOf(_database), Is.EquivalentTo(rows.Select(json)));
    }

    [Test]
    public async Task Times_are_read_as_UTC()
    {
        await _database.AddAsync(fullRows());
        await using var db = _database.Open();
        var times = new[] { (await db.AuditEntries.SingleAsync()).At, (await db.ApiErrors.SingleAsync()).At, (await db.StoredSettings.SingleAsync()).Changed };
        Assert.That(times.Select(t => (t, t.Kind)), Is.All.EqualTo((noon, DateTimeKind.Utc)));
        Assert.That(await db.AuditEntries.CountAsync(e => e.At <= noon), Is.EqualTo(1));
    }

    [Test]
    public async Task An_entry_stays_when_its_account_is_deleted()
    {
        var ada = await _database.AddAccountAsync("ada");
        await _database.AddAsync(new AuditEntry { At = noon, Kind = "AccountDisabled", ActorId = ada.Id, AccountId = ada.Id, Server = "web" });
        await using var db = _database.Open();
        await db.Accounts.ExecuteDeleteAsync();
        Assert.That((await db.AuditEntries.SingleAsync()).AccountId, Is.EqualTo(ada.Id));
    }

    [Test]
    public async Task Random_data_stays_out()
    {
        await using var db = _database.Open();
        await db.Populate(30, 10, NullLogger.Instance);
        Assert.That(await db.Accounts.CountAsync(), Is.EqualTo(30));
        Assert.That(await contentOf(_database), Is.Empty);
    }

    [Test]
    public async Task A_copy_takes_all_tables_along([Values] bool fromSqlite)
    {
        await using var sqlite = new AdministrationDatabase();
        await sqlite.MigrateAsync();
        var (from, to) = fromSqlite ? (sqlite, _database) : (_database, sqlite);
        await from.AddAsync(fullRows());
        using var log = new TestLog();
        await using var services = new ServiceCollection().AddLogging(b => b.AddProvider(log)).BuildServiceProvider();
        var command = CliHelper.Parse(["database", "copy", "--to-db-connection-string", "target", "--accept-data-loss"],
            o => o.AddDatabaseCliOptions<DatabaseEngine>((info, _) => (info.ConnectionString == null ? from : to).Open()));
        Assert.That(await command.CliAction!(services), Is.Zero, log.Text);
        Assert.That(await contentOf(to), Is.EquivalentTo(fullRows().Select(json)));
    }

    /// <summary>A row of each table with every column, and texts as long as they may be. Always the same rows.</summary>
    private static object[] fullRows() =>
    [
        new AuditEntry
        {
            Id = new Guid("019b0000-0000-7000-8000-000000000001"),
            At = noon,
            Kind = text(100),
            ActorId = new Guid("019b0000-0000-7000-8000-000000000002"),
            ActorName = text(100),
            AccountId = new Guid("019b0000-0000-7000-8000-000000000003"),
            Target = text(200),
            Server = text(64),
            RequestId = text(64),
            Changes = text(8000)
        },
        new ApiError
        {
            Id = new Guid("019b0000-0000-7000-8000-000000000004"),
            At = noon,
            Status = 409,
            Code = text(100),
            Message = text(500),
            ExceptionType = text(200),
            Method = text(10),
            Path = text(500),
            AccountId = new Guid("019b0000-0000-7000-8000-000000000003"),
            Server = text(64),
            RequestId = text(64)
        },
        new StoredSetting { Name = text(200), Value = text(2000), Changed = noon }
    ];

    private static ApiError leastError() => new() { At = noon, Status = 500, Method = "GET", Path = "/", Server = "web", RequestId = "1" };

    // Letters that need two bytes in most databases.
    private static string text(int length) => new('\u00e9', length);

    private static string json(object row) => JsonSerializer.Serialize(row, row.GetType());

    private static async Task<string[]> contentOf(AdministrationDatabase database)
    {
        await using var db = database.Open();
        object[] rows = [.. await db.AuditEntries.ToArrayAsync(), .. await db.ApiErrors.ToArrayAsync(), .. await db.StoredSettings.ToArrayAsync()];
        return [.. rows.Select(json)];
    }
}
