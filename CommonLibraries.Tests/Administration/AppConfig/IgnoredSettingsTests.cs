using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>Saved values that another version of the application left behind.</summary>
public class IgnoredSettingsTests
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
    public async Task The_application_starts_and_the_page_marks_them()
    {
        await _database.StoreAsync(("DeliverySettings:PerDay", "50"), ("DeliverySettings:Window", "soon"), ("DeliverySettings:Carrier", "Bike"),
            ("DeliverySettings:Color", "red"));
        await using var app = await AppConfigTestApp.StartAsync(_database, new() { ["DeliverySettings:PerDay"] = "7" }, _log);
        Assert.That((app.Delivery().PerDay, app.Delivery().Window, app.Delivery().Carrier), Is.EqualTo((7, TimeSpan.FromDays(2), "Bike")));
        Assert.That(_log.Text, Does.Contain("Warning: The saved value of the setting DeliverySettings:PerDay does not count, and the default applies: " +
            "The field PerDay must be between 1 and 20. Save it again").And.Contain("The saved setting DeliverySettings:Color does not count"));

        var cookie = await app.SignInAdministratorAsync(_database);
        var page = await app.SettingsAsync(cookie);
        Assert.That(((int)page.Field("PerDay")["value"]!, (bool)page.Field("PerDay")["stored"]!, (string)page.Field("PerDay")["ignored"]!),
            Is.EqualTo((7, true, "The field PerDay must be between 1 and 20.")));
        Assert.That((string)page.Field("Window")["ignored"]!, Is.EqualTo("This needs a duration."));
        Assert.That(page["unknown"]!.AsArray().Select(n => (string)n!), Is.EqualTo(["DeliverySettings:Color"]));
        Assert.That(await linesAsync(app), Is.EqualTo(new[]
        {
            ("UseStored", "true", StatusState.Ok), ("Changed", "1", StatusState.None),
            ("Ignored", "DeliverySettings:PerDay, DeliverySettings:Window, DeliverySettings:Color", StatusState.Warning)
        }));

        await app.SaveAsync(cookie, new() { ["PerDay"] = 7 }, reset: ["DeliverySettings:Window", "DeliverySettings:Color"]);
        Assert.That(await _database.StoredAsync(), Is.EqualTo(["DeliverySettings:Carrier=Bike", "DeliverySettings:PerDay=7"]));
        Assert.That(await _database.AppConfigAuditAsync(), Is.EqualTo(
        [
            """AppConfigChanged [{"field":"DeliverySettings:Color"},{"field":"DeliverySettings:PerDay","old":"50","new":7},{"field":"DeliverySettings:Window","old":"soon","new":"2.00:00:00"}]"""
        ]));
        Assert.That(await linesAsync(app), Is.EqualTo(new[] { ("UseStored", "true", StatusState.Ok), ("Changed", "2", StatusState.None) }));
    }

    [Test]
    public async Task When_a_rule_is_broken_by_several_none_of_the_class_counts()
    {
        await _database.StoreAsync(("DeliverySettings:PerDay", "12"), ("DeliverySettings:Express", "true"), ("DeliverySettings:Carrier", "Bike"),
            ("Administration:App:Name", "Corner Shop"));
        await using var app = await AppConfigTestApp.StartAsync(_database, log: _log);
        Assert.That((app.Delivery().PerDay, app.Delivery().Express, app.Delivery().Carrier), Is.EqualTo((6, false, "Post")));
        var cookie = await app.SignInAdministratorAsync(_database);
        var page = await app.SettingsAsync(cookie);
        Assert.That((string)page.Field("Carrier")["ignored"]!, Is.EqualTo("Express delivers at most 10 a day."));
        Assert.That(page.Field("Administration:App:Name")["ignored"], Is.Null);

        // Another value of the class would not count either, so it is refused. A reset that does not help yet is not.
        using (var refused = await app.TrySaveAsync(cookie, new() { ["Price"] = 3 }))
            Assert.That(await refused.Content.ReadAsStringAsync(), Does.Contain("Express delivers at most 10 a day."));
        await app.SaveAsync(cookie, reset: ["DeliverySettings:Carrier"]);
        await app.SaveAsync(cookie, reset: ["DeliverySettings:Express"]);
        Assert.That(app.Delivery().PerDay, Is.EqualTo(12));
    }

    [Test]
    public async Task A_reset_that_would_break_a_rule_is_refused()
    {
        await using var app = await AppConfigTestApp.StartAsync(_database, new() { ["DeliverySettings:Express"] = "true" });
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { ["Express"] = false, ["PerDay"] = 12 });
        using var refused = await app.TrySaveAsync(cookie, reset: ["DeliverySettings:Express"]);
        Assert.That(await refused.Content.ReadAsStringAsync(), Does.Contain("Express delivers at most 10 a day."));
        Assert.That(app.Delivery().PerDay, Is.EqualTo(12));
    }

    [Test]
    public async Task Switched_off_the_status_warns()
    {
        await using var app = await AppConfigTestApp.StartAsync(_database, new() { ["Administration:Settings:UseStored"] = "false" });
        Assert.That(await linesAsync(app), Is.EqualTo(new[] { ("UseStored", "false", StatusState.Warning) }));
    }

    private static async Task<(string Name, string Value, StatusState State)[]> linesAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return [.. (await scope.ServiceProvider.GetServices<IStatusSource>().OfType<AppConfigStatus>().Single().GetAsync(default)).Select(l => (l.Name, l.Value, l.State))];
    }
}
