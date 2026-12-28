using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>Settings in multi-node installations: saved on one node, used on all.</summary>
public class AppConfigRefreshTests
{
    private AdministrationDatabase _database = null!;
    private TestLog _log = null!;

    [SetUp]
    public void Start() => (_database, _log) = (new AdministrationDatabase(), new TestLog());

    [TearDown]
    public async Task Stop()
    {
        _log.Dispose();
        await _database.DisposeAsync();
    }

    [Test]
    public async Task Another_node_has_them_after_the_interval()
    {
        await using var first = await AppConfigTestApp.StartAsync(_database);
        await using var second = await AppConfigTestApp.StartAsync(_database, log: _log, sync: true);
        var cookie = await first.SignInAdministratorAsync(_database);
        await first.SaveAsync(cookie, new() { ["PerDay"] = 9 });
        await AppConfigTestApp.UntilAsync(() => second.Delivery().PerDay == 9, "the second node has the new value");
        await first.SaveAsync(cookie, resetAll: true);
        await AppConfigTestApp.UntilAsync(() => second.Delivery().PerDay == 6, "the second node has the default");
        Assert.That(_log.Text.Split("Settings changed: DeliverySettings:PerDay"), Has.Length.EqualTo(3), "one line for each change");
        Assert.That(_log.Text, Does.Not.Contain("Information: Hosted job: 'ConfigSync' completed"), "a line each second would hide the others");
    }

    [Test]
    public async Task Every_node_shows_the_same_page_before_it_has_the_values()
    {
        await using var first = await AppConfigTestApp.StartAsync(_database);
        await using var second = await AppConfigTestApp.StartAsync(_database);
        var cookie = await first.SignInAdministratorAsync(_database);
        var page = await first.SaveAsync(cookie, new() { ["PerDay"] = 9 });
        Assert.That(second.Delivery().PerDay, Is.EqualTo(6));
        Assert.That((await second.SettingsAsync(cookie)).ToJsonString(), Is.EqualTo(page.ToJsonString()));
        await second.SaveAsync(cookie, new() { ["Carrier"] = "Bike" });
        Assert.That((second.Delivery().PerDay, second.Delivery().Carrier), Is.EqualTo((9, "Bike")), "a save loads all of them");
    }

    [Test]
    public async Task Switched_off_a_node_has_only_what_it_saved_itself()
    {
        await using var first = await AppConfigTestApp.StartAsync(_database);
        await using var second = await AppConfigTestApp.StartAsync(_database);
        var cookie = await first.SignInAdministratorAsync(_database);
        await first.SaveAsync(cookie, new() { ["PerDay"] = 9 });
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.That((first.Delivery().PerDay, second.Delivery().PerDay), Is.EqualTo((9, 6)));
    }

    [Test]
    public async Task While_the_database_is_away_the_values_stay()
    {
        await using var app = await AppConfigTestApp.StartAsync(_database, log: _log, sync: true);
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { ["PerDay"] = 9 });
        var loader = app.Services.GetRequiredService<AppConfigLoader>();
        await using var db = _database.Open();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE StoredSettings RENAME TO Away");
        await AppConfigTestApp.UntilAsync(() => loader.IsBehind, "the node notices");
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.That(app.Delivery().PerDay, Is.EqualTo(9));
        Assert.That(_log.Text.Split("The saved settings cannot be read"), Has.Length.EqualTo(2), "one line, not one for each attempt");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE Away RENAME TO StoredSettings");
        // The number last: the node looks at it first, and loads the values only when it has changed.
        await db.StoredSettings.Where(s => s.Name == "DeliverySettings:PerDay").ExecuteUpdateAsync(set => set.SetProperty(s => s.Value, "4"));
        await db.StoredSettings.Where(s => s.Name == "Version").ExecuteUpdateAsync(set => set.SetProperty(s => s.Value, "5"));
        await AppConfigTestApp.UntilAsync(() => app.Delivery().PerDay == 4, "it goes on");
        await AppConfigTestApp.UntilAsync(() => _log.Text.Contains("The saved settings can be read again"), "the log says so");
    }
}
