using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CommonLibraries.Tests.Administration.Audit;

public class ApplicationAuditTests
{
    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AdministrationDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task Start_and_stop_are_there_with_the_server()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, new() { ["Administration:ServerName"] = "web-1" });
        Assert.That(await entriesAsync(), Is.EqualTo(["ApplicationStarted web-1"]));
        await app.StopAsync();
        Assert.That(await entriesAsync(), Is.EqualTo(["ApplicationStarted web-1", "ApplicationStopped web-1"]));
    }

    [Test]
    public async Task A_start_that_fails_leaves_nothing()
    {
        Assert.That(async () => await AdministrationTestApp.StartAsync(_database, builder: b => b.Services.AddHostedService(_ =>
            new AtStart(() => throw new IOException("The port is taken.")))), Throws.InstanceOf<IOException>());
        Assert.That(await entriesAsync(), Is.Empty);
    }

    [Test]
    public async Task The_application_runs_and_stops_when_the_audit_cannot_be_written()
    {
        using var log = new TestLog();
        await using var app = await AdministrationTestApp.StartAsync(_database, log: log, builder: b => b.Services.AddHostedService(_ => new AtStart(async () =>
        {
            await using var db = _database.Open();
            await db.Database.ExecuteSqlRawAsync("DROP TABLE AuditEntries");
        })));
        Assert.That(log.Text, Does.Contain("Warning: The audit has no entry ApplicationStarted of this server"));
        await app.StopAsync();
        Assert.That(log.Text, Does.Contain("Warning: The audit has no entry ApplicationStopped of this server"));
    }

    /// <summary>A part of the application that does something while it starts.</summary>
    private sealed class AtStart(Func<Task> action) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => action();

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private async Task<string[]> entriesAsync()
    {
        await using var db = _database.Open();
        return await db.AuditEntries.OrderBy(e => e.At).Select(e => $"{e.Kind} {e.Server}").ToArrayAsync();
    }
}
