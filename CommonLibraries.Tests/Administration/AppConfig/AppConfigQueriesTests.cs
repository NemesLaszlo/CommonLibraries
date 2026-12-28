using System.Net;
using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Tests.Administration.AppConfig.Logo;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>What the page asks the database, on every engine.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
public class AppConfigQueriesTests(DatabaseEngine engine)
{
    private AdministrationDatabase _database = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => _database = new AdministrationDatabase(engine, inFile: true);

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task Settings_are_saved_loaded_and_reset()
    {
        await using var first = await AppConfigTestApp.StartAsync(_database);
        var cookie = await first.SignInAdministratorAsync(_database);
        await first.SaveAsync(cookie, new() { ["PerDay"] = 9, ["Carrier"] = "M\u00fcller \ud83d\ude9a", ["Window"] = 7200 });
        await using (var second = await AppConfigTestApp.StartAsync(_database))
            Assert.That((second.Delivery().PerDay, second.Delivery().Carrier, second.Delivery().Window),
                Is.EqualTo((9, "M\u00fcller \ud83d\ude9a", TimeSpan.FromHours(2))));
        await first.SaveAsync(cookie, new() { ["PerDay"] = 8 }, reset: ["DeliverySettings:Carrier"]);
        Assert.That(await _database.StoredAsync(), Is.EqualTo(["DeliverySettings:PerDay=8", "DeliverySettings:Window=02:00:00"]));
        var page = await first.SaveAsync(cookie, resetAll: true);
        Assert.That(await _database.StoredAsync(), Is.Empty);
        Assert.That((long)page["version"]!, Is.EqualTo(3));
    }

    [Test]
    public async Task Of_several_saves_at_once_one_is_stored_as_a_whole()
    {
        await using var app = await AppConfigTestApp.StartAsync(_database);
        var cookie = await app.SignInAdministratorAsync(_database);
        for (var version = 0; version < 3; version++)
        {
            var results = await Task.WhenAll(Enumerable.Range(1, 8).Select(async i =>
            {
                using var response = await app.TrySaveAsync(cookie, new() { ["PerDay"] = i, ["Volume"] = version * 100 + i }, version: version);
                return (Number: i, response.StatusCode);
            }));
            Assert.That(results.Select(r => r.StatusCode).Order(), Is.EqualTo(Enumerable.Repeat(HttpStatusCode.Conflict, 7).Prepend(HttpStatusCode.OK)));
            var saved = results.Single(r => r.StatusCode == HttpStatusCode.OK).Number;
            Assert.That(await _database.StoredAsync(), Is.EqualTo(new[] { $"DeliverySettings:PerDay={saved}", $"DeliverySettings:Volume={version * 100 + saved}" })
                .Or.EqualTo(new[] { $"DeliverySettings:Volume={version * 100 + saved}" }), "6 is the default, which has no row");
            Assert.That((app.Delivery().PerDay, app.Delivery().Volume), Is.EqualTo((saved, version * 100L + saved)));
        }
        Assert.That(await _database.AppConfigAuditAsync(), Has.Length.EqualTo(3));
    }

    [Test]
    public async Task Of_several_logos_at_once_one_is_stored_with_its_file()
    {
        var logos = new TestLogoFiles();
        await using var app = await AppConfigTestApp.StartAsync(_database, logos: logos);
        var cookie = await app.SignInAdministratorAsync(_database);
        for (var version = 0; version < 3; version++)
        {
            var codes = await Task.WhenAll(Enumerable.Range(1, 5).Select(async i =>
            {
                using var response = await LogoTests.SendFileAsync(app, HttpMethod.Put, cookie, $"{LogoTests.LogoPath}?version={version}",
                    [.. LogoTypeTests.Png, (byte)i]);
                return response.StatusCode;
            }));
            Assert.That(codes.Order(), Is.EqualTo(Enumerable.Repeat(HttpStatusCode.Conflict, 4).Prepend(HttpStatusCode.OK)));
            Assert.That(await _database.StoredAsync(), Is.EqualTo(new[] { $"Administration:App:Logo={logos.Files.Keys.Single()}" }));
        }
        await app.SaveAsync(cookie, resetAll: true);
        Assert.That((logos.Files.Count, (await _database.StoredAsync()).Length), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Servers_that_start_together_add_one_row_that_counts()
    {
        await _database.MigrateAsync();
        var apps = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AppConfigTestApp.StartAsync(_database)));
        foreach (var app in apps)
        {
            // The jobs that ran at the start still use the database until the application has stopped.
            await app.StopAsync();
            await app.DisposeAsync();
        }
        await using var db = _database.Open();
        Assert.That(await db.StoredSettings.Select(s => $"{s.Name}={s.Value}").ToListAsync(), Is.EqualTo([$"{StoredSetting.Version}=0"]));
    }
}
