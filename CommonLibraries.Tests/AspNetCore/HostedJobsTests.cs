using CommonLibraries.AspNetCore.HostedJobs;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.AspNetCore;

public class HostedJobsTests
{
    private sealed class JobSettings : HostedJobSettings
    {
    }

    private sealed class CountingJob(IOptionsMonitor<JobSettings> settings) : IHostedJob<JobSettings>
    {
        public int Runs;

        public bool Fail { get; set; }

        public bool Block { get; set; }

        public bool Canceled { get; private set; }

        public string Name => "Counting";

        public IOptionsMonitor<JobSettings> GetSettings() => settings;

        public async Task Run(JobSettings settings, IServiceProvider services, CancellationToken cancelToken)
        {
            Interlocked.Increment(ref Runs);
            if (Fail)
                throw new InvalidOperationException("the job is broken");
            if (!Block)
                return;
            try
            {
                await Task.Delay(Timeout.Infinite, cancelToken);
            }
            catch (OperationCanceledException)
            {
                Canceled = true;
                throw;
            }
        }
    }

    private static readonly DateTime noon = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    private static HostedJobSchedule schedule(string? firstRunAt, string interval, TimeZoneInfo? zone = null) => new(new IntervalSettings
    {
        FirstRunAt = firstRunAt == null ? null : TimeSpan.Parse(firstRunAt),
        Interval = TimeSpan.Parse(interval)
    }, zone ?? TimeZoneInfo.Utc);

    private static List<string> nextRuns(HostedJobSchedule schedule, DateTime from, int count)
    {
        var runs = new List<string>();
        HostedJobSlot? slot = null;
        for (var i = 0; i < count; i++)
        {
            slot = schedule.NextSlot(slot?.Utc ?? from, slot);
            runs.Add(slot.Utc.ToString("dd HH:mm"));
        }
        return runs;
    }

    [Test]
    public void Without_a_time_the_job_runs_at_once() =>
        Assert.That(nextRuns(schedule(null, "02:00"), noon, 3), Is.EqualTo(["15 12:00", "15 14:00", "15 16:00"]));

    [Test]
    public void A_daily_job_runs_at_its_time() =>
        Assert.That(nextRuns(schedule("03:30", "1.00:00"), noon, 2), Is.EqualTo(["16 03:30", "17 03:30"]));

    [Test]
    public void Runs_within_a_day_start_again_at_the_time_of_the_first() =>
        Assert.That(nextRuns(schedule("01:00", "10:00"), noon, 4), Is.EqualTo(["15 21:00", "16 01:00", "16 11:00", "16 21:00"]));

    [Test]
    public void A_missed_time_is_not_made_up_for()
    {
        var hourly = schedule(null, "01:00");
        var first = hourly.NextSlot(noon, null);
        Assert.That(hourly.NextSlot(noon.AddHours(5.5), first).Utc, Is.EqualTo(noon.AddHours(6)));
    }

    // 29 March 2026: 02:30 does not exist. 25 October 2026: 02:30 is there twice.
    [TestCase("2026-03-28T12:00:00Z", "29 01:30", "30 00:30")]
    [TestCase("2026-10-24T12:00:00Z", "25 00:30", "26 01:30")]
    public void A_daily_job_runs_once_when_the_clock_changes(string from, string first, string second)
    {
        var budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
        Assert.That(nextRuns(schedule("02:30", "1.00:00", budapest), DateTime.Parse(from).ToUniversalTime(), 2), Is.EqualTo([first, second]));
    }

    [Test]
    public async Task A_job_waits_until_the_application_is_ready()
    {
        await using var app = await startJob("00:00:01");
        var job = app.Services.GetRequiredService<CountingJob>();
        await Task.Delay(300);
        Assert.That(job.Runs, Is.Zero);
        app.Common().InitializeHostedJobs();
        Assert.That(() => job.Runs, Is.GreaterThanOrEqualTo(2).After(5000, 20));
    }

    [TestCase("00:00:01", "Debug")]
    [TestCase("00:01:00", "Information")]
    public async Task A_job_that_runs_every_few_seconds_does_not_fill_the_log(string interval, string level)
    {
        using var log = new TestLog();
        await using var app = await startJob(interval, log: log);
        app.Common().InitializeHostedJobs();
        Assert.That(() => log.Text, Does.Contain($"{level}: Hosted job: 'Counting' completed successfully").After(5000, 20));
    }

    [Test]
    public async Task A_failed_run_does_not_stop_the_schedule()
    {
        using var log = new TestLog();
        await using var app = await startJob("00:00:01", log: log);
        var job = app.Services.GetRequiredService<CountingJob>();
        job.Fail = true;
        app.Common().InitializeHostedJobs();
        Assert.That(() => job.Runs, Is.GreaterThanOrEqualTo(2).After(5000, 20));
        Assert.That(log.Text, Does.Contain("the job is broken"));
    }

    [Test]
    public async Task A_running_job_is_not_started_again_and_is_canceled_at_the_end()
    {
        var app = await startJob("00:00:01");
        var job = app.Services.GetRequiredService<CountingJob>();
        job.Block = true;
        app.Common().InitializeHostedJobs();
        await Task.Delay(1500);
        Assert.That(job.Runs, Is.EqualTo(1));
        await app.StopAsync();
        Assert.That(job.Canceled, Is.True);
        await app.DisposeAsync();
    }

    [Test]
    public async Task A_job_can_be_enabled_while_the_application_runs()
    {
        await using var app = await startJob("01:00", enabled: false);
        var job = app.Services.GetRequiredService<CountingJob>();
        app.Common().InitializeHostedJobs();
        app.Configuration["Job:Enabled"] = "true";
        ((IConfigurationRoot)app.Configuration).Reload();
        Assert.That(() => job.Runs, Is.EqualTo(1).After(5000, 20));
    }

    [Test]
    public async Task An_interval_that_may_miss_its_days_is_reported()
    {
        using var log = new TestLog();
        await using var app = await startJob("7.00:00:00", b => b["Job:IntervalSettings:DayFilter:0"] = "Monday", log: log);
        app.Common().InitializeHostedJobs();
        Assert.That(() => log.Text, Does.Contain("may never meet").After(5000, 20));
    }

    [Test]
    public async Task Filters_skip_a_run()
    {
        using var log = new TestLog();
        await using var app = await startJob("01:00", b => b["Job:IntervalSettings:MonthFilter:0"] = DateTime.Now.AddMonths(2).Month.ToString(), log: log);
        app.Common().InitializeHostedJobs();
        Assert.That(() => log.Text, Does.Contain("does not match month filter").After(5000, 20));
        Assert.That(app.Services.GetRequiredService<CountingJob>().Runs, Is.Zero);
    }

    private static Task<WebApplication> startJob(string interval, Action<IConfiguration>? configure = null, bool enabled = true, TestLog? log = null) =>
        TestApp.StartAsync(b =>
        {
            b.Configuration["Job:Enabled"] = enabled.ToString();
            b.Configuration["Job:IntervalSettings:Interval"] = interval;
            configure?.Invoke(b.Configuration);
            b.Services.Configure<JobSettings>(b.Configuration.GetSection("Job"));
            b.Services.Common().AddHostedJob<CountingJob, JobSettings>();
        }, _ => { }, log: log);
}
