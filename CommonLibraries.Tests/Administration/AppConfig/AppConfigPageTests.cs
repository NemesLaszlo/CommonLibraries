using System.Net;
using System.Text.Json.Nodes;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Services.Audit;
using CommonLibraries.Administration.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>What an administrator sees and saves on the app configuration page.</summary>
public class AppConfigPageTests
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

    private Task<WebApplication> startAsync(Dictionary<string, string?>? settings = null, Action<WebApplicationBuilder>? builder = null) =>
        AppConfigTestApp.StartAsync(_database, settings, _log, builder);

    [Test]
    public async Task The_page_has_the_settings_with_their_rules()
    {
        await using var app = await startAsync(new() { ["DeliverySettings:PerDay"] = "7", ["Administration:ServerName"] = "web-1" });
        var page = await app.SettingsAsync(await app.SignInAdministratorAsync(_database));
        Assert.That(page["groups"]!.AsArray().Select(g => (string)g!["name"]!),
            Is.EqualTo(["Administration:App", "Administration:Audit", "Administration:ApiErrors", "DeliverySettings", "LoginSettings:Local"]));
        Assert.That(((string)page["answeredBy"]!, (long)page["version"]!, (bool)page["useStored"]!, page["unknown"]!.AsArray().Count),
            Is.EqualTo(("web-1", 0L, true, 0)));
        Assert.That(page.Field("PerDay").ToJsonString(), Is.EqualTo("""{"name":"DeliverySettings:PerDay","type":"Number","value":7,"default":7,"stored":false""" +
            ""","ignored":null,"withoutValues":false,"min":1,"max":20,"maxLength":null,"required":false,"choices":null}"""));
        Assert.That(page.Field("Window").ToJsonString(), Does.Contain("""type":"Duration","value":172800,""").And.Contain("\"min\":3600,\"max\":2592000"));
        Assert.That(page.Field("Price").ToJsonString(), Does.Contain("""type":"Decimal","value":4.5,""").And.Contain("\"min\":0.5,\"max\":100"));
        Assert.That(page.Field("Kind").ToJsonString(), Does.Contain("""type":"Choice","value":"Home",""").And.Contain("\"choices\":[\"Home\",\"Shop\"]"));
        Assert.That(page.Field("Carrier").ToJsonString(), Does.Contain("\"maxLength\":10,\"required\":true"));
        Assert.That(page.Field("Map").ToJsonString(), Does.Contain("\"maxLength\":2000,\"required\":false"));
        Assert.That((bool)page.Field("ReportTo")["withoutValues"]!, Is.True);
        Assert.That((long)page.Field("Administration:Audit:KeepFor")["value"]!, Is.EqualTo(365 * 86400));
    }

    [Test]
    public async Task A_save_counts_at_once_and_after_a_restart()
    {
        await using (var app = await startAsync())
        {
            var cookie = await app.SignInAdministratorAsync(_database);
            var page = await app.SaveAsync(cookie, new()
            {
                ["PerDay"] = 9,
                ["Express"] = true,
                ["Volume"] = 1,
                ["Price"] = 1.25m,
                ["Window"] = 7200,
                ["Kind"] = "Shop",
                ["Carrier"] = "Bike",
                ["Map"] = "https://example.com/map",
                ["Administration:App:Name"] = "Corner Shop"
            });
            Assert.That((long)page["version"]!, Is.EqualTo(1));
            Assert.That(((int)page.Field("PerDay")["value"]!, (int)page.Field("PerDay")["default"]!, (bool)page.Field("PerDay")["stored"]!), Is.EqualTo((9, 6, true)));
            check(app);
            Assert.That(_log.Text, Does.Contain("Information: Settings changed: Administration:App:Name, DeliverySettings:Carrier").And.Not.Contain("Corner Shop"));
        }
        await using var restarted = await startAsync();
        check(restarted);

        static void check(WebApplication app)
        {
            var settings = app.Delivery();
            Assert.That((settings.PerDay, settings.Express, settings.Volume, settings.Price, settings.Window, settings.Kind, settings.Carrier, settings.Map),
                Is.EqualTo((9, true, 1L, 1.25m, TimeSpan.FromHours(2), DeliveryKind.Shop, "Bike", "https://example.com/map")));
            Assert.That(app.Services.GetRequiredService<IOptionsMonitor<ApplicationSettings>>().CurrentValue.Name, Is.EqualTo("Corner Shop"));
        }
    }

    [Test]
    public async Task One_entry_of_the_audit_says_what_changed()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { ["PerDay"] = 9, ["Window"] = 7200, ["ReportTo"] = "ada@example.com" });
        await app.SaveAsync(cookie, new() { ["PerDay"] = 8 }, reset: ["DeliverySettings:Window"]);
        await app.SaveAsync(cookie, reset: ["DeliverySettings:PerDay"]);
        await app.SaveAsync(cookie, resetAll: true);
        Assert.That(await _database.AppConfigAuditAsync(), Is.EqualTo(
        [
            """AppConfigChanged [{"field":"DeliverySettings:PerDay","old":6,"new":9},{"field":"DeliverySettings:ReportTo"},{"field":"DeliverySettings:Window","old":"2.00:00:00","new":"02:00:00"}]""",
            """AppConfigChanged [{"field":"DeliverySettings:PerDay","old":9,"new":8},{"field":"DeliverySettings:Window","old":"02:00:00","new":"2.00:00:00"}]""",
            """AppConfigReset [{"field":"DeliverySettings:PerDay","old":8,"new":6}]""",
            """AppConfigReset [{"field":"DeliverySettings:ReportTo"}]"""
        ]));
        await using var db = _database.Open();
        Assert.That(await db.AuditEntries.Where(e => e.Kind.StartsWith("AppConfig")).AllAsync(e => e.ActorId != null), Is.True);
        Assert.That(_log.Text, Does.Not.Contain("ada@example.com"));
    }

    [Test]
    public async Task A_reset_goes_back_to_the_file()
    {
        await using var app = await startAsync(new() { ["DeliverySettings:PerDay"] = "7", ["DeliverySettings:Carrier"] = "Bike" });
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { ["PerDay"] = 9, ["Carrier"] = "Ship", ["Express"] = true });
        var page = await app.SaveAsync(cookie, reset: ["deliverysettings:perday", "DeliverySettings:Price", "Nothing"]);
        Assert.That((app.Delivery().PerDay, app.Delivery().Carrier), Is.EqualTo((7, "Ship")));
        Assert.That((bool)page.Field("PerDay")["stored"]!, Is.False);
        page = await app.SaveAsync(cookie, new() { ["Price"] = 3 }, resetAll: true);
        Assert.That((app.Delivery().Carrier, app.Delivery().Express, app.Delivery().Price), Is.EqualTo(("Bike", false, 3m)));
        Assert.That(await _database.StoredAsync(), Is.EqualTo(["DeliverySettings:Price=3"]));
        Assert.That((long)page["version"]!, Is.EqualTo(3));
    }

    [Test]
    public async Task What_is_not_valid_is_named_and_nothing_is_saved()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        using var response = await app.TrySaveAsync(cookie, new()
        {
            ["Express"] = true,
            ["PerDay"] = 21,
            ["Price"] = "much",
            ["Kind"] = "Plane",
            ["Carrier"] = "",
            ["Map"] = "javascript:alert(1)",
            ["ReportTo"] = "a\nb",
            ["Administration:App:Name"] = new string('n', 51),
            ["Countries"] = "HU",
            ["Administration:ServerName"] = "web-9"
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var error = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.That((string)error["error"]!, Is.EqualTo("InvalidInput"));
        Assert.That(error["details"]!.AsObject().ToDictionary(d => d.Key, d => (string)d.Value!.AsArray().Single()!), Is.EquivalentTo(new Dictionary<string, string>
        {
            ["DeliverySettings:PerDay"] = "The field PerDay must be between 1 and 20.",
            ["DeliverySettings:Price"] = "This needs a number.",
            ["DeliverySettings:Kind"] = "Possible values: Home, Shop.",
            ["DeliverySettings:Carrier"] = "The Carrier field is required.",
            ["DeliverySettings:Map"] = "Map needs a complete address that begins with http:// or https://.",
            ["DeliverySettings:ReportTo"] = "The text has a line break or another character that is not visible.",
            ["Administration:App:Name"] = "The field Name must be a string or array type with a maximum length of '50'.",
            ["DeliverySettings:Countries"] = "There is no such setting.",
            ["Administration:ServerName"] = "There is no such setting."
        }));
        Assert.That(await _database.StoredAsync(), Is.Empty);
        Assert.That(await _database.AppConfigAuditAsync(), Is.Empty);
        Assert.That((long)(await app.SettingsAsync(cookie))["version"]!, Is.Zero);
    }

    [Test]
    public async Task A_text_that_does_not_fit_its_column_is_refused()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { ["ReportTo"] = new string('r', 2000) });
        using var response = await app.TrySaveAsync(cookie, new() { ["ReportTo"] = new string('r', 2001) });
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("longer than 2000 characters"));
    }

    [Test]
    public async Task Values_that_do_not_go_together_are_refused()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { ["Express"] = true });
        using var response = await app.TrySaveAsync(cookie, new() { ["PerDay"] = 12 });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("""{"DeliverySettings:PerDay":["Express delivers at most 10 a day."]}"""));
        await app.SaveAsync(cookie, new() { ["PerDay"] = 12, ["Express"] = false });
        Assert.That(app.Delivery().PerDay, Is.EqualTo(12));
    }

    [Test]
    public async Task Of_two_who_opened_the_page_only_the_first_can_save()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        await app.SaveAsync(cookie, new() { ["PerDay"] = 9 });
        using var late = await app.TrySaveAsync(cookie, new() { ["PerDay"] = 8 }, version: 0);
        Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var early = await app.TrySaveAsync(cookie, new() { ["PerDay"] = 8 }, version: 2);
        Assert.That(early.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var none = await app.SendJsonAsync(HttpMethod.Put, AppConfigTestApp.Path, new { resetAll = true }, cookie);
        Assert.That(none.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), "without a version");
        Assert.That(await _database.StoredAsync(), Is.EqualTo(["DeliverySettings:PerDay=9"]));
    }

    [Test]
    public async Task A_page_may_send_everything_and_only_what_changed_is_saved()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        var page = await app.SaveAsync(cookie, new() { ["PerDay"] = 9 });
        var all = page["groups"]!.AsArray().SelectMany(g => g!["fields"]!.AsArray()).ToDictionary(f => (string)f!["name"]!, object? (f) => f!["value"]);
        page = await app.SaveAsync(cookie, all);
        Assert.That((long)page["version"]!, Is.EqualTo(1), "nothing was different");
        all["DeliverySettings:Carrier"] = "Bike";
        await app.SaveAsync(cookie, all);
        Assert.That(await _database.StoredAsync(), Is.EqualTo(["DeliverySettings:Carrier=Bike", "DeliverySettings:PerDay=9"]));
        Assert.That(await _database.AppConfigAuditAsync(), Has.Length.EqualTo(2));
    }

    [Test]
    public async Task Switched_off_the_page_only_removes()
    {
        await _database.StoreAsync(("DeliverySettings:PerDay", "8"), ("DeliverySettings:Carrier", "Bike"), ("DeliverySettings:Express", "true"));
        await using var app = await startAsync(new() { ["Administration:Settings:UseStored"] = "false" });
        var cookie = await app.SignInAdministratorAsync(_database);
        var page = await app.SettingsAsync(cookie);
        Assert.That(((bool)page["useStored"]!, (int)page.Field("PerDay")["value"]!, (bool)page.Field("PerDay")["stored"]!), Is.EqualTo((false, 6, true)));
        using (var response = await app.TrySaveAsync(cookie, new() { ["PerDay"] = 9 }))
            Assert.That((response.StatusCode, await response.Content.ReadAsStringAsync()),
                Is.EqualTo((HttpStatusCode.BadRequest, 0)).Using<(HttpStatusCode, string), (HttpStatusCode, int)>((a, b) => a.Item1 == b.Item1 && a.Item2.Contains("UseStored is false")));
        await app.SaveAsync(cookie, reset: ["DeliverySettings:PerDay"]);
        Assert.That(await _database.StoredAsync(), Is.EqualTo(["DeliverySettings:Carrier=Bike", "DeliverySettings:Express=true"]));
        await app.SaveAsync(cookie, resetAll: true);
        Assert.That(await _database.StoredAsync(), Is.Empty);
        Assert.That(await _database.AppConfigAuditAsync(), Has.Length.EqualTo(2).And.All.StartsWith("AppConfigReset"));
        Assert.That(app.Delivery().Carrier, Is.EqualTo("Post"));
    }

    [Test]
    public async Task Without_an_entry_of_the_audit_nothing_is_saved()
    {
        await using var app = await startAsync(builder: b => b.Services.AddScoped<IAuditService, NoAudit>());
        var cookie = await app.SignInAdministratorAsync(_database);
        using var response = await app.TrySaveAsync(cookie, new() { ["PerDay"] = 9 });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(await _database.StoredAsync(), Is.Empty);
        Assert.That((long)(await app.SettingsAsync(cookie))["version"]!, Is.Zero);
        Assert.That(app.Delivery().PerDay, Is.EqualTo(6));
    }

    [Test]
    public async Task Code_of_the_application_that_fails_on_a_change_does_not_fail_the_save()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInAdministratorAsync(_database);
        using var listener = app.Services.GetRequiredService<IOptionsMonitor<DeliverySettings>>().OnChange(_ => throw new InvalidOperationException("Listener"));
        await app.SaveAsync(cookie, new() { ["PerDay"] = 9 });
        await app.SaveAsync(cookie, new() { ["PerDay"] = 8 });
        Assert.That(app.Delivery().PerDay, Is.EqualTo(8));
        Assert.That(_log.Text, Does.Contain("Error: The new settings count, but code of the application that listens to changes failed").And.Contain("Listener"));
        Assert.That(app.Services.GetRequiredService<AppConfigLoader>().IsBehind, Is.False);
    }

    private sealed class NoAudit : IAuditService
    {
        public void Add(Enum kind, Guid? accountId = null, string? target = null, IEnumerable<AuditChange>? changes = null, AuditActor? actor = null)
        {
            if (kind is AdministrationAuditKind.AppConfigChanged)
                throw new IOException("The audit is full.");
        }

        public IReadOnlyList<AuditChange> ChangesOf<TEntity>(TEntity entity, IEnumerable<string> fields, IEnumerable<string>? withoutValues = null)
            where TEntity : class => [];
    }
}
