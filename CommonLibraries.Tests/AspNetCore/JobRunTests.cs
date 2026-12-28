using CommonLibraries.AspNetCore.HostedJobs;
using CommonLibraries.AspNetCore.HostedJobs.Runs;
using CommonLibraries.Core.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Tests.AspNetCore;

[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class JobRunTests(DatabaseEngine engine)
{
    private readonly TestClock _clock = new();
    private readonly TestLog _log = new();
    private StoreDatabase _database = null!;
    private ServiceProvider _services = null!;

    private IJobRunService Runs => _services.GetRequiredService<IJobRunService>();

    [OneTimeSetUp]
    public async Task Create()
    {
        _database = await StoreDatabase.CreateAsync(engine);
        _services = servicesFor(_database);
    }

    [OneTimeTearDown]
    public async Task Delete()
    {
        _log.Dispose();
        if (_services != null)
            await _services.DisposeAsync();
        if (_database != null)
            await _database.DisposeAsync();
    }

    [Test]
    public async Task A_daily_job_runs_on_the_day_that_has_23_hours()
    {
        Assert.That(await Runs.TryClaimAsync("daily", new JobSettings()), Is.True);
        _clock.Ahead += TimeSpan.FromHours(23);
        Assert.That(await Runs.TryClaimAsync("daily", new JobSettings()), Is.True);
        _clock.Ahead += TimeSpan.FromHours(12);
        Assert.That(await Runs.TryClaimAsync("daily", new JobSettings()), Is.False);
        Assert.That(_log.Text, Does.Contain("Information: Hosted job: 'daily' ran less than 1.00:00:00 ago on one of the servers"));
    }

    [Test]
    public async Task Jobs_do_not_wait_for_each_other()
    {
        Assert.That(await Runs.TryClaimAsync("one", every(TimeSpan.FromHours(1))), Is.True);
        Assert.That(await Runs.TryClaimAsync("two", every(TimeSpan.FromHours(1))), Is.True);
    }

    [Test]
    public async Task A_job_that_runs_every_few_seconds_does_not_fill_the_log()
    {
        await Runs.TryClaimAsync("quick", every(TimeSpan.FromSeconds(50)));
        Assert.That(await Runs.TryClaimAsync("quick", every(TimeSpan.FromSeconds(50))), Is.False);
        Assert.That(_log.Text, Does.Contain("Debug: Hosted job: 'quick' ran less"));
    }

    [Test]
    public async Task Of_many_servers_one_runs_the_job()
    {
        for (var round = 0; round < 3; round++)
        {
            var claims = Enumerable.Range(0, 8).Select(_ => Task.Run(() => Runs.TryClaimAsync("shared", every(TimeSpan.FromHours(1)))));
            Assert.That((await Task.WhenAll(claims)).Count(c => c), Is.EqualTo(1), $"round {round}");
            _clock.Ahead += TimeSpan.FromHours(1);
        }
    }

    [Test]
    public async Task A_claim_of_a_server_with_a_wrong_clock_does_not_stop_the_job()
    {
        await using (var db = _database.Open())
        {
            db.JobRuns.Add(new JobRun { Job = "future", LastClaim = _clock.GetUtcNow().UtcDateTime.AddYears(1) });
            await db.SaveChangesAsync();
        }
        Assert.That(await Runs.TryClaimAsync("future", new JobSettings()), Is.True);
        Assert.That(await Runs.TryClaimAsync("future", new JobSettings()), Is.False);
    }

    [Test]
    public async Task An_error_of_the_database_is_not_taken_for_a_lost_claim()
    {
        await using var empty = new StoreDatabase(engine);
        await using var services = servicesFor(empty);
        Assert.That(() => services.GetRequiredService<IJobRunService>().TryClaimAsync("job", new JobSettings()), Throws.Exception);
    }

    [Test]
    public async Task A_name_that_is_too_long_is_refused_on_every_engine()
    {
        Assert.That(() => Runs.TryClaimAsync(new string('a', 101), new JobSettings()), Throws.ArgumentException);
        Assert.That(await Runs.TryClaimAsync(new string('a', 100), new JobSettings()), Is.True);
    }

    private ServiceProvider servicesFor(StoreDatabase database)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Debug).AddProvider(_log));
        services.AddSingleton<TimeProvider>(_clock);
        services.Common().AddDatabase(database.Settings, StoreDatabase.Factory);
        services.Common().AddJobRuns<StoreDb>();
        services.Common().AddJobRuns<StoreDb>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static JobSettings every(TimeSpan interval) => new() { IntervalSettings = new IntervalSettings { Interval = interval } };

    private sealed class JobSettings : HostedJobSettings;
}

public class JobSettingsTests
{
    private sealed class CleanupSettings : HostedJobSettings;

    [TestCase("03:00:00", "07:00:00", false)]
    [TestCase("03:00:00", "06:00:00", true)]
    [TestCase("03:00:00", "7.00:00:00", true)]
    [TestCase("03:00:00", null, true)]
    [TestCase(null, "07:00:00", true)]
    public void A_schedule_that_does_not_fill_the_day_evenly_is_refused(string? firstRunAt, string? interval, bool isFine)
    {
        var settings = read(("FirstRunAt", firstRunAt), ("Interval", interval));
        Assert.That(settings.Problems, Is.EqualTo(isFine ? [] : new[]
        {
            "Cleanup:IntervalSettings:Interval has to divide a day evenly, such as 06:00:00, because FirstRunAt is set."
        }));
    }

    [Test]
    public void A_filter_with_a_typing_error_is_refused() =>
        Assert.That(read(("DayFilter:0", "Monday"), ("DayFilter:1", "Tusday")).Problems, Is.EqualTo(new[]
        {
            "Cleanup:IntervalSettings:DayFilter:1 has to be one of Sunday, Monday, Tuesday, Wednesday, Thursday, Friday, Saturday."
        }));

    private static SettingsReader read(params (string Name, string? Value)[] schedule)
    {
        var values = schedule.Where(s => s.Value != null).ToDictionary(s => $"Cleanup:IntervalSettings:{s.Name}", s => s.Value);
        var settings = new SettingsReader(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        settings.ReadJob<CleanupSettings>("Cleanup");
        return settings;
    }
}
