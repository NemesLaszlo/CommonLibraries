using System.Diagnostics;
using CommonLibraries.Administration;
using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CommonLibraries.Tests.Administration.Status;

/// <summary>What the status page says, and what it does when a part of it does not answer.</summary>
public class StatusTests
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
    public async Task It_names_the_server_and_what_it_runs_on()
    {
        await using var app = await startAsync(new() { ["Administration:ServerName"] = "web-1" });
        var page = await app.ReadStatusAsync(_database);
        Assert.That((string)page["server"]!, Is.EqualTo("web-1"));
        Assert.That(page["sections"]!.AsArray().Select(s => (string)s!["name"]!),
            Is.EqualTo(new[] { "Application", "Database", "Login", "Jobs", "AppConfig", "ApiErrors", "LogFiles" }));

        Assert.That(page.Line("Application", "Processors"), Is.EqualTo(($"{Environment.ProcessorCount}", "Number", "None")));
        Assert.That(page.Line("Application", "User").Value, Is.EqualTo(Environment.UserName));
        Assert.That(page.Line("Application", "Environment").Value, Is.EqualTo("Production"));
        Assert.That(long.Parse(page.Line("Application", "MemoryBytes").Value), Is.GreaterThan(10_000_000));
        Assert.That(page.Line("Application", "OperatingSystem").Value, Is.Not.Empty);
        Assert.That(page.Line("Application", "Version").Value, Is.Not.Empty);
        Assert.That(DateTime.Parse(page.Line("Application", "Started").Value).ToUniversalTime(), Is.LessThan(DateTime.UtcNow));
    }

    [Test]
    public async Task It_counts_every_request_also_those_that_find_nothing()
    {
        await using var app = await startAsync();
        var before = long.Parse((await app.ReadStatusAsync(_database)).Line("Application", "Requests").Value);
        for (var i = 0; i < 5; i++)
            (await app.SendAsync(HttpMethod.Get, "no/such/page")).Dispose();
        // Signing in and reading the page again are two more.
        Assert.That(long.Parse((await app.ReadStatusAsync(_database)).Line("Application", "Requests").Value), Is.EqualTo(before + 7));
    }

    [Test]
    public async Task It_says_how_people_sign_in_and_whether_they_can_register()
    {
        await using var app = await startAsync(new() { ["LoginSettings:Local:AllowRegistration"] = "true" });
        var page = await app.ReadStatusAsync(_database);
        Assert.That(page.Line("Login", "Methods").Value, Is.EqualTo("local"));
        Assert.That(page.Line("Login", "RegistrationOpen"), Is.EqualTo(("true", "YesNo", "None")));

        app.Configuration["LoginSettings:Local:AllowRegistration"] = "false";
        ((IConfigurationRoot)app.Configuration).Reload();
        Assert.That((await app.ReadStatusAsync(_database)).Line("Login", "RegistrationOpen").Value, Is.EqualTo("false"));
    }

    [Test]
    public async Task A_health_check_shows_its_result_but_not_its_reason()
    {
        await using var app = await startAsync(builder: b => b.Services.AddHealthChecks()
            .AddCheck("mail", () => HealthCheckResult.Healthy())
            .AddCheck("files", () => HealthCheckResult.Degraded("the share at secret-host is slow"))
            .AddCheck("payment", () => throw new InvalidOperationException("no answer from secret-host")));
        var page = await app.ReadStatusAsync(_database);
        Assert.That(page.Line("Health", "Check", "mail"), Is.EqualTo(("Healthy", "Text", "Ok")));
        Assert.That(page.Line("Health", "Check", "files"), Is.EqualTo(("Degraded", "Text", "Warning")));
        Assert.That(page.Line("Health", "Check", "payment"), Is.EqualTo(("Unhealthy", "Text", "Error")));
        Assert.That(page.ToJsonString(), Does.Not.Contain("secret-host"));
    }

    [Test]
    public async Task A_part_that_fails_or_hangs_has_a_line_and_the_others_answer()
    {
        await using var app = await startAsync(status: s => s.AddStatus<BrokenSource>().AddStatus<UnmadeSource>().AddStatus<HangingSource>().AddStatus<ShopSource>());
        var watch = Stopwatch.StartNew();
        var page = await app.ReadStatusAsync(_database);
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(20)));
        Assert.That(page.Line("Status", "NotAvailable", nameof(BrokenSource)), Is.EqualTo(("Failed", "Text", "Error")));
        Assert.That(page.Line("Status", "NotAvailable", nameof(UnmadeSource)), Is.EqualTo(("Failed", "Text", "Error")));
        Assert.That(page.Line("Status", "NotAvailable", nameof(HangingSource)), Is.EqualTo(("Late", "Text", "Error")));
        Assert.That(page.Line("Shop", "OpenOrders"), Is.EqualTo(("3", "Number", "None")));
        Assert.That(page.ToJsonString(), Does.Not.Contain("the shelf is empty"));
        Assert.That(_log.Text, Does.Contain("The status page has no lines of BrokenSource: Failed").And.Contain("the shelf is empty"));
    }

    [Test]
    public async Task A_password_in_an_address_is_hidden()
    {
        await using var app = await startAsync(status: s => s.AddStatus<ShopSource>());
        Assert.That((await app.ReadStatusAsync(_database)).Line("Shop", "Warehouse").Value, Does.Contain("warehouse.example.com").And.Not.Contain("hunter2"));
    }

    private Task<WebApplication> startAsync(Dictionary<string, string?>? settings = null, Action<AdministrationBuilder>? status = null,
        Action<WebApplicationBuilder>? builder = null) =>
        AdministrationTestApp.StartAsync(_database, settings, status, builder, log: _log);

    private sealed class ShopSource : IStatusSource
    {
        public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken) => Task.FromResult<IReadOnlyList<StatusLine>>(
            [StatusLine.Number("Shop", "OpenOrders", 3), StatusLine.Text("Shop", "Warehouse", "https://shop:hunter2@warehouse.example.com/stock")]);
    }

    private sealed class BrokenSource : IStatusSource
    {
        public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken) => throw new InvalidOperationException("the shelf is empty");
    }

    // Nobody registered what it needs.
    private sealed class UnmadeSource(BrokenSource missing, Uri another) : IStatusSource
    {
        public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken) =>
            Task.FromResult<IReadOnlyList<StatusLine>>([StatusLine.Text("Shop", $"{missing}", $"{another}")]);
    }

    private sealed class HangingSource : IStatusSource
    {
        // It does not look at the token.
        public async Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), CancellationToken.None);
            return [];
        }
    }
}
