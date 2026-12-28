using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.CleanUp;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.CleanUp;

/// <summary>What the clean-up deletes from the database, on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class CleanUpServiceTests(DatabaseEngine engine)
{
    private AdministrationDatabase _database = null!;
    private TestLog _log = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => (_database, _log) = (new AdministrationDatabase(engine, inFile: true), new TestLog());

    [TearDown]
    public async Task Stop()
    {
        _log.Dispose();
        await _database.DisposeAsync();
    }

    [Test]
    public async Task What_is_older_than_its_time_goes_and_the_rest_stays()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, log: _log);
        await _database.AddAsync(entry(1000), entry(366), entry(364), entry(0), error(1000), error(91), error(89), error(0));
        await runAsync(app);
        Assert.That(await daysLeftAsync(), Is.EqualTo("364 0 | 89 0"));
        Assert.That(_log.Text, Does.Contain("Information: Deleted because of their age: 2 audit entries, 2 API errors and 0 log files"));
    }

    [Test]
    public async Task A_shorter_time_counts_at_the_next_run()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, log: _log);
        await _database.AddAsync(entry(100), entry(40), entry(20), error(40), error(3), error(1));
        await runAsync(app);
        Assert.That(await daysLeftAsync(), Is.EqualTo("100 40 20 | 40 3 1"));
        Assert.That(_log.Text, Does.Not.Contain("Deleted because"), "nothing to say");

        app.Configuration["Administration:Audit:KeepFor"] = "30.00:00:00";
        app.Configuration["Administration:ApiErrors:KeepFor"] = "2.00:00:00";
        ((IConfigurationRoot)app.Configuration).Reload();
        await runAsync(app);
        Assert.That(await daysLeftAsync(), Is.EqualTo("20 | 1"));
    }

    [Test]
    public async Task Several_nodes_may_do_it_at_once()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, log: _log);
        object[] rows = [.. Enumerable.Range(0, 2000).SelectMany(i => new object[] { entry(360 + i % 20), error(85 + i % 20) })];
        await _database.AddAsync(rows);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => runAsync(app))));

        await using var db = _database.Open();
        Assert.That(await db.AuditEntries.Where(e => e.Kind == "Test").Select(e => e.At).MinAsync(), Is.GreaterThan(DateTime.UtcNow.AddDays(-365).AddMinutes(-10)));
        Assert.That(await db.ApiErrors.Select(e => e.At).MinAsync(), Is.GreaterThan(DateTime.UtcNow.AddDays(-90).AddMinutes(-10)));
        Assert.That((await db.AuditEntries.CountAsync(e => e.Kind == "Test"), await db.ApiErrors.CountAsync()), Is.EqualTo((500, 500)));
    }

    [Test]
    public async Task When_one_part_fails_the_others_are_done()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, log: _log);
        await _database.AddAsync(entry(1000), error(1000));
        await using (var db = _database.Open())
            await db.Database.ExecuteSqlRawAsync(engine switch
            {
                DatabaseEngine.SqlServer => "EXEC sp_rename 'AuditEntries', 'Away'",
                DatabaseEngine.MySql => "ALTER TABLE AuditEntries RENAME TO Away",
                _ => "ALTER TABLE \"AuditEntries\" RENAME TO \"Away\""
            });
        var problem = await Assert.ThrowsAsync<AggregateException>(() => runAsync(app));
        Assert.That(problem!.InnerExceptions, Has.Count.EqualTo(1));
        await using var after = _database.Open();
        Assert.That(await after.ApiErrors.CountAsync(), Is.Zero);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task The_job_does_it_at_the_start_unless_it_is_switched_off(bool enabled)
    {
        await _database.MigrateAsync();
        await _database.AddAsync(error(1000));
        await using var app = await AdministrationTestApp.StartAsync(_database, new() { ["Administration:CleanUp:Enabled"] = $"{enabled}" }, log: _log);
        for (var i = 0; i < (enabled ? 200 : 20) && await countAsync() > 0; i++)
            await Task.Delay(100);
        Assert.That(await countAsync(), Is.EqualTo(enabled ? 0 : 1));
        await app.StopAsync();
    }

    private static async Task runAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ICleanUpService>().RunAsync(CancellationToken.None);
    }

    private async Task<int> countAsync()
    {
        await using var db = _database.Open();
        return await db.ApiErrors.CountAsync();
    }

    private async Task<string> daysLeftAsync()
    {
        await using var db = _database.Open();
        var entries = await db.AuditEntries.Where(e => e.Kind == "Test").OrderBy(e => e.At).Select(e => e.Target).ToListAsync();
        var errors = await db.ApiErrors.OrderBy(e => e.At).Select(e => e.Path).ToListAsync();
        return $"{string.Join(" ", entries)} | {string.Join(" ", errors)}";
    }

    private static AuditEntry entry(int days) => new() { At = DateTime.UtcNow.AddDays(-days), Kind = "Test", Server = "web-1", Target = $"{days}" };

    private static ApiError error(int days) => new()
    {
        At = DateTime.UtcNow.AddDays(-days),
        Status = 500,
        Method = "GET",
        Path = $"{days}",
        Server = "web-1",
        RequestId = "1"
    };
}
