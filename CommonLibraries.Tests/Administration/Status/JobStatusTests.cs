using System.Text.Json.Nodes;
using CommonLibraries.AspNetCore.HostedJobs;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.Status;

/// <summary>The lines about the scheduled jobs.</summary>
public class JobStatusTests
{
    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AdministrationDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task A_job_shows_its_last_run_and_the_next_one()
    {
        await using var app = await startAsync(new() { ["Stock:Enabled"] = "true" }, start: true);
        var page = await waitForAsync(app, p => p.Line("Jobs", "State", "Stock").Value == "Waiting");
        var (value, type, state) = page.Line("Jobs", "LastRun", "Stock");
        Assert.That((type, state), Is.EqualTo(("Time", "Ok")));
        Assert.That(DateTime.Parse(value).ToUniversalTime(), Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(1)));
        Assert.That(DateTime.Parse(page.Line("Jobs", "NextRun", "Stock").Value).ToUniversalTime(),
            Is.EqualTo(DateTime.UtcNow.AddDays(1)).Within(TimeSpan.FromMinutes(1)));
        Assert.That(page.Line("Jobs", "State", "Administration clean-up").Value, Is.EqualTo("Off"), "switched off for the tests");
    }

    [Test]
    public async Task A_job_that_failed_is_an_error()
    {
        await using var app = await startAsync(new() { ["Stock:Enabled"] = "true", ["Stock:Fail"] = "true" }, start: true);
        var page = await waitForAsync(app, p => p.Line("Jobs", "State", "Stock").Value == "Waiting");
        Assert.That(page.Line("Jobs", "LastRun", "Stock").State, Is.EqualTo("Error"));
    }

    [Test]
    public async Task A_job_that_the_application_has_not_started_is_a_warning()
    {
        await using var app = await startAsync(new() { ["Stock:Enabled"] = "true" }, start: false);
        var page = await app.ReadStatusAsync(_database);
        Assert.That(page.Line("Jobs", "State", "Stock"), Is.EqualTo(("NotStarted", "Text", "Warning")));
        Assert.That(page.ToJsonString(), Does.Not.Contain("LastRun\",\"subject\":\"Stock"));
    }

    private Task<WebApplication> startAsync(Dictionary<string, string?> settings, bool start) =>
        AdministrationTestApp.StartAsync(_database, settings, builder: b =>
        {
            b.Services.Configure<StockSettings>(b.Configuration.GetSection("Stock"));
            b.Services.Common().AddHostedJob<StockJob, StockSettings>();
        }, use: app =>
        {
            if (start)
                app.Common().InitializeHostedJobs();
        });

    /// <summary>The page as soon as it fits, or as it is after ten seconds.</summary>
    private async Task<JsonNode> waitForAsync(WebApplication app, Func<JsonNode, bool> fits)
    {
        var page = await app.ReadStatusAsync(_database);
        for (var i = 0; i < 100 && !fits(page); i++)
        {
            await Task.Delay(100);
            page = await app.ReadStatusAsync(_database);
        }
        return page;
    }

    private sealed class StockSettings : HostedJobSettings
    {
        public bool Fail { get; set; }
    }

    private sealed class StockJob(IOptionsMonitor<StockSettings> settings) : IHostedJob<StockSettings>
    {
        public string Name => "Stock";

        public IOptionsMonitor<StockSettings> GetSettings() => settings;

        public Task Run(StockSettings settings, IServiceProvider services, CancellationToken cancelToken) =>
            settings.Fail ? throw new InvalidOperationException("no stock") : Task.CompletedTask;
    }
}
