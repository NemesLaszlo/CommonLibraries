using System.Net;
using CommonLibraries.AspNetCore.Health;
using CommonLibraries.AspNetCore.HostedJobs.Runs;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CommonLibraries.Tests.AspNetCore;

public class HealthTests
{
    private sealed class Away : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            throw new IOException("The password is secret.");
    }

    private sealed class Hanging : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return HealthCheckResult.Healthy();
        }
    }

    [Test]
    public async Task A_server_with_all_it_needs_is_ready()
    {
        await using var database = await StoreDatabase.CreateAsync(DatabaseEngine.Sqlite);
        await using var app = await startAsync(b => addDatabaseAndCache(b, database));
        Assert.That(await askAsync(app, "/health/ready"),
            Is.EqualTo((HttpStatusCode.OK, """{"status":"Healthy","checks":{"database":"Healthy","cache":"Healthy"}}""")));
        Assert.That(await askAsync(app, "/health/live"), Is.EqualTo((HttpStatusCode.OK, """{"status":"Healthy","checks":{}}""")));
    }

    [Test]
    public async Task A_database_without_tables_is_not_ready()
    {
        await using var database = new StoreDatabase(DatabaseEngine.Sqlite);
        await using var app = await startAsync(b => addDatabaseAndCache(b, database));
        Assert.That(await askAsync(app, "/health/ready"),
            Is.EqualTo((HttpStatusCode.ServiceUnavailable, """{"status":"Unhealthy","checks":{"database":"Unhealthy","cache":"Healthy"}}""")));
        Assert.That((await askAsync(app, "/health/live")).Status, Is.EqualTo(HttpStatusCode.OK), "a restart would not help");
    }

    [Test]
    public async Task What_is_optional_is_only_named_and_the_reason_is_in_the_log()
    {
        using var log = new TestLog();
        await using var app = await startAsync(b =>
        {
            b.Services.Common().Health.AddOptionalCheck<Away>("files");
            b.Services.Common().Health.AddOptionalCheck<Hanging>("mail");
        }, log);
        var started = TimeProvider.System.GetTimestamp();
        Assert.That(await askAsync(app, "/health/ready"),
            Is.EqualTo((HttpStatusCode.OK, """{"status":"Degraded","checks":{"files":"Degraded","mail":"Degraded"}}""")));
        Assert.That(TimeProvider.System.GetElapsedTime(started), Is.LessThan(TimeSpan.FromSeconds(4)),
            "one that hangs must not hold up the answer");
        Assert.That(log.Text, Does.Contain("The password is secret."));
    }

    [Test]
    public async Task A_server_without_checks_is_ready()
    {
        await using var app = await startAsync(_ => { });
        Assert.That(await askAsync(app, "/health/ready"), Is.EqualTo((HttpStatusCode.OK, """{"status":"Healthy","checks":{}}""")));
    }

    [Test]
    public async Task A_server_that_stops_gets_no_more_requests()
    {
        await using var app = await startAsync(b => b.Services.Common().Health.AddOptionalCheck<Away>("files"));
        app.Lifetime.StopApplication();
        Assert.That(await askAsync(app, "/health/ready"),
            Is.EqualTo((HttpStatusCode.ServiceUnavailable, """{"status":"Unhealthy","checks":{}}""")));
        Assert.That((await askAsync(app, "/health/live")).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Nobody_needs_a_login_and_no_answer_is_kept()
    {
        await using var app = await startAsync(_ => { });
        var endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints;
        Assert.That(endpoints, Has.Count.EqualTo(2));
        Assert.That(endpoints.All(e => e.Metadata.GetMetadata<IAllowAnonymous>() != null), Is.True);

        using var client = app.GetTestClient();
        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/health/ready"));
        Assert.That((response.StatusCode, response.Headers.CacheControl?.NoStore), Is.EqualTo((HttpStatusCode.OK, true)));
    }

    [Test]
    public async Task Many_questions_run_the_checks_once()
    {
        var asked = 0;
        await using var services = new ServiceCollection().AddLogging().AddHealthChecks()
            .AddAsyncCheck("slow", async () =>
            {
                Interlocked.Increment(ref asked);
                await Task.Delay(50);
                return HealthCheckResult.Healthy();
            }, [ReadyChecks.Tag])
            .AddCheck("of the application", () => HealthCheckResult.Unhealthy()).Services.BuildServiceProvider();
        var clock = new TestClock();
        var checks = new ReadyChecks(services.GetRequiredService<HealthCheckService>(), clock);

        var reports = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => checks.RunAsync()));
        await checks.RunAsync();
        Assert.That(asked, Is.EqualTo(1));
        Assert.That(reports[0].Status, Is.EqualTo(HealthStatus.Healthy), "other checks of the application do not count");

        clock.Ahead += ReadyChecks.KeepFor;
        await checks.RunAsync();
        Assert.That(asked, Is.EqualTo(2));
    }

    private static void addDatabaseAndCache(WebApplicationBuilder builder, StoreDatabase database)
    {
        builder.Services.Common().AddDatabase(database.Settings, StoreDatabase.Factory);
        builder.Services.Common().Cache.AddMemoryCache();
        builder.Services.Common().Health.AddDatabaseCheck<StoreDb, JobRun>();
        builder.Services.Common().Health.AddCacheCheck();
    }

    private static Task<WebApplication> startAsync(Action<WebApplicationBuilder> configure, TestLog? log = null) =>
        TestApp.StartAsync(configure, app => app.MapHealth(), log: log);

    private static async Task<(HttpStatusCode Status, string Body)> askAsync(WebApplication app, string path)
    {
        using var client = app.GetTestClient();
        using var response = await client.GetAsync(path);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }
}
