using CommonLibraries.AspNetCore.Cache;
using CommonLibraries.AspNetCore.LongPollingJobs;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Tests.AspNetCore;

[TestFixture(false)]
[TestFixture(true)]
public class LongPollingJobsTests(bool useCache)
{
    private sealed record Input(string Text, Genre Genre);

    private sealed class ReverseJob(LibraryDbContext db) : Job<TestError, Input, int, string>
    {
        public int InitCalls { get; set; }

        protected override async Task<string> Work(Input context, CancellationToken cancelToken)
        {
            await ReportProgress(50);
            Log.LogInformation("Working on {Id}", Id);
            var jobs = await db.LongPollingJobs.CountAsync(cancelToken);
            return $"{new string([.. context.Text.Reverse()])} {jobs} {InitCalls}";
        }
    }

    /// <summary>Stores the first value only when a later one is already there.</summary>
    private sealed class LateCache : JsonCache
    {
        private readonly InMemoryCache _inner = new(new MemoryCache(new MemoryCacheOptions()));
        private readonly TaskCompletionSource _laterIsStored = new();
        private int _writes;

        public TaskCompletionSource FirstIsComing { get; } = new();

        public override Task RemoveAsync(string key, CancellationToken cancelToken = default) => _inner.RemoveAsync(key, cancelToken);

        protected override async Task<string?> ReadAsync(string key, CancellationToken cancelToken) => (await _inner.GetAsync<Text>(key, cancelToken))?.Json;

        protected override async Task WriteAsync(string key, string json, CacheOptions options, CancellationToken cancelToken)
        {
            var isFirst = Interlocked.Increment(ref _writes) == 1;
            if (isFirst)
            {
                FirstIsComing.SetResult();
                await _laterIsStored.Task;
            }
            await _inner.SetAsync(key, new Text { Json = json }, options, cancelToken);
            if (!isFirst)
                _laterIsStored.TrySetResult();
        }

        private sealed class Text
        {
            public string Json { get; set; } = "";
        }
    }

    /// <summary>Does something right before or right after the end of a job is stored.</summary>
    private sealed class AtTheEnd(bool isStored, Func<Guid, Task> action) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!isStored)
                await actAsync(eventData);
            return result;
        }

        public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (isStored)
                await actAsync(eventData);
            return result;
        }

        private async Task actAsync(DbContextEventData eventData)
        {
            if (eventData.Context!.ChangeTracker.Entries<LongPollingJobInfo>().SingleOrDefault()?.Entity is { Ended: not null } job)
                await action(job.Id);
        }
    }

    private SqliteLibrary _library = null!;

    [SetUp]
    public void CreateLibrary() => _library = new SqliteLibrary();

    [TearDown]
    public void DropLibrary() => _library.Dispose();

    [Test]
    public async Task A_short_job_is_done_with_the_first_answer()
    {
        await using var app = await start();
        await using var scope = app.Services.CreateAsyncScope();
        var info = await jobs(scope).StartJob<ReverseJob, Input, int, string>(new Input("abc", Genre.Poetry), extraInit: j => j.InitCalls++,
            customJobHoldbackTime: TimeSpan.FromSeconds(10));
        Assert.Multiple(() =>
        {
            Assert.That(info.Status, Is.EqualTo(LongPollingJobStatus.Success));
            Assert.That(info.Result, Is.EqualTo("cba 1 1"));
            Assert.That(info.Progress, Is.EqualTo(50));
            Assert.That(info.Context, Is.EqualTo(new Input("abc", Genre.Poetry)));
            Assert.That((info.JobName, info.InstanceId), Is.EqualTo(("ReverseJob", "node-1")));
            Assert.That(info.Ended, Is.GreaterThanOrEqualTo(info.Started));
            Assert.That((info.Started.Kind, info.Ended?.Kind), Is.EqualTo((DateTimeKind.Utc, (DateTimeKind?)DateTimeKind.Utc)));
        });
        var stored = await _library.CreateContext().LongPollingJobs.SingleAsync();
        Assert.That(stored.ContextJson, Does.Contain("Poetry"), "stored with the JSON options of the application");
    }

    [Test]
    public async Task A_job_outlives_its_request()
    {
        await using var app = await start();
        var release = new TaskCompletionSource();
        Guid id;
        await using (var request = app.Services.CreateAsyncScope())
        {
            var info = await jobs(request).StartLambdaJob("slow", 5, async (n, services, _, progress, _) =>
            {
                await progress("started");
                await release.Task;
                // Services of the request would be disposed by now.
                return n + await services.GetRequiredService<LibraryDbContext>().Authors.CountAsync();
            }, customJobHoldbackTime: TimeSpan.Zero);
            Assert.That(info.Status, Is.EqualTo(LongPollingJobStatus.Running));
            id = info.Id;
        }
        release.SetResult();
        await using var poll = app.Services.CreateAsyncScope();
        var done = await jobs(poll).GetJobInfo<int, string, int>(id, TimeSpan.FromSeconds(10));
        Assert.That((done!.Status, done.Result, done.Progress), Is.EqualTo((LongPollingJobStatus.Success, 5, "started")));
    }

    [Test]
    public async Task Errors_reach_the_caller_like_those_of_a_request()
    {
        await using var app = await start();
        var known = await run<int>(app, (_, _) => throw new AppException<TestError>(TestError.NotFound, "No such book", 404));
        var unknown = await run<int>(app, (_, _) => throw new InvalidOperationException("the password is 1234"));
        // Cancelled from inside the job, so neither a timeout nor the user.
        var canceled = await run<int>(app, (_, _) => throw new TaskCanceledException("a call inside timed out"));
        Assert.Multiple(() =>
        {
            Assert.That((known.Status, known.Error?.Error, known.Error?.Message), Is.EqualTo((LongPollingJobStatus.Error, (TestError?)TestError.NotFound, "No such book")));
            Assert.That((unknown.Status, unknown.Error?.Message), Is.EqualTo((LongPollingJobStatus.Error, "Something went wrong")));
            Assert.That(canceled.Status, Is.EqualTo(LongPollingJobStatus.Error));
        });
    }

    [Test]
    public async Task A_job_that_takes_too_long_is_stopped()
    {
        await using var app = await start();
        var info = await run<int>(app, async (_, cancel) => { await Task.Delay(Timeout.Infinite, cancel); return 1; }, TimeSpan.FromMilliseconds(200));
        Assert.That(info.Status, Is.EqualTo(LongPollingJobStatus.TimedOut));
    }

    [Test]
    public async Task A_job_can_be_canceled()
    {
        await using var app = await start();
        await using var scope = app.Services.CreateAsyncScope();
        var info = await startEndless(scope);
        Assert.Multiple(async () =>
        {
            Assert.That(await jobs(scope).RequestCancelAsync(info.Id, "another name"), Is.EqualTo(CancelRequestResult.NotRunning));
            Assert.That(await jobs(scope).RequestCancelAsync(info.Id, "endless"), Is.EqualTo(CancelRequestResult.CanceledOnThisNode));
        });
        var done = await jobs(scope).GetJobInfo<int, string, int>(info.Id, TimeSpan.FromSeconds(10));
        Assert.That(done!.Status, Is.EqualTo(LongPollingJobStatus.Canceled));
        Assert.That(await jobs(scope).RequestCancelAsync(info.Id), Is.EqualTo(CancelRequestResult.NotRunning));
    }

    [Test]
    public async Task A_job_that_has_ended_cannot_be_canceled([Values] bool isStored, [Values] bool otherServersCanCancel)
    {
        WebApplication app = null!;
        var answer = new TaskCompletionSource<CancelRequestResult>();
        app = await start(otherServersCanCancel ? TimeSpan.FromMinutes(1) : null, atTheEnd: new AtTheEnd(isStored, async id =>
        {
            await using var scope = app.Services.CreateAsyncScope();
            answer.SetResult(await jobs(scope).RequestCancelAsync(id));
        }));
        await using var _ = app;
        var info = await run(app, (n, _) => Task.FromResult(n));
        Assert.That(await answer.Task.WaitAsync(TimeSpan.FromSeconds(10)), Is.EqualTo(CancelRequestResult.NotRunning));
        Assert.That((info.Status, info.Result), Is.EqualTo((LongPollingJobStatus.Success, 1)));
    }

    [Test]
    public async Task A_job_that_ends_before_it_hears_of_another_server_keeps_its_result()
    {
        await using var other = await start(TimeSpan.FromMinutes(1));
        var answer = new TaskCompletionSource<CancelRequestResult>();
        await using var app = await start(TimeSpan.FromMinutes(1), atTheEnd: new AtTheEnd(isStored: false, async id =>
        {
            await using var scope = other.Services.CreateAsyncScope();
            answer.SetResult(await jobs(scope).RequestCancelAsync(id));
        }));
        await run(app, (n, _) => Task.FromResult(n));
        Assert.That(await answer.Task.WaitAsync(TimeSpan.FromSeconds(10)), Is.EqualTo(CancelRequestResult.Requested));
        Assert.That(() => statusInDatabase(), Is.EqualTo(LongPollingJobStatus.Success).After(5000, 20));
    }

    [Test]
    public async Task Another_server_can_cancel_a_job()
    {
        using var log = new TestLog();
        await using var first = await start(TimeSpan.FromSeconds(1), log);
        await using var second = await start(TimeSpan.FromSeconds(1));
        await using var firstScope = first.Services.CreateAsyncScope();
        await using var secondScope = second.Services.CreateAsyncScope();
        var info = await startEndless(firstScope);
        Assert.That(await jobs(secondScope).RequestCancelAsync(info.Id), Is.EqualTo(CancelRequestResult.Requested));
        Assert.That(() => log.Text, Does.Contain("was canceled on another server").And.Contain("was canceled").After(5000, 20));
        var done = await jobs(secondScope).GetJobInfo<int, string, int>(info.Id);
        Assert.That(done!.Status, Is.EqualTo(LongPollingJobStatus.Canceled));
    }

    [Test]
    public async Task A_state_that_reaches_the_cache_too_late_does_not_hide_the_end()
    {
        if (!useCache)
            Assert.Ignore("Without a cache every state comes from the database.");
        var cache = new LateCache();
        await using var app = await start(cache: cache);
        await using var scope = app.Services.CreateAsyncScope();
        var started = await jobs(scope).StartLambdaJob("test", 1, async (n, _, _, _, _) =>
        {
            await cache.FirstIsComing.Task;
            return n;
        }, customJobHoldbackTime: TimeSpan.Zero);
        Assert.That(started.Status, Is.EqualTo(LongPollingJobStatus.Running));
        var ended = await jobs(scope).GetJobInfo<int, string, int>(started.Id, TimeSpan.FromSeconds(3));
        Assert.That(ended!.Status, Is.EqualTo(LongPollingJobStatus.Success));
    }

    [Test]
    public async Task A_timeout_that_no_timer_can_hold_is_refused()
    {
        await using var app = await start();
        await using var scope = app.Services.CreateAsyncScope();
        foreach (var timeout in new[] { TimeSpan.MaxValue, TimeSpan.Zero })
            Assert.That(() => jobs(scope).StartJob<ReverseJob, Input, int, string>(new Input("abc", Genre.Poetry), timeout), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.That(await _library.CreateContext().LongPollingJobs.CountAsync(), Is.Zero);
        var info = await jobs(scope).StartJob<ReverseJob, Input, int, string>(new Input("abc", Genre.Poetry), Timeout.InfiniteTimeSpan,
            customJobHoldbackTime: TimeSpan.FromSeconds(10));
        Assert.That(info.Status, Is.EqualTo(LongPollingJobStatus.Success));
    }

    [Test]
    public async Task An_unknown_id_has_no_job()
    {
        await using var app = await start();
        await using var scope = app.Services.CreateAsyncScope();
        Assert.That(await jobs(scope).GetJobInfo<int, string, int>(Guid.NewGuid()), Is.Null);
    }

    private LongPollingJobStatus statusInDatabase()
    {
        using var db = _library.CreateContext();
        return db.LongPollingJobs.Single().Status;
    }

    private static ILongPollingJobService<TestError> jobs(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ILongPollingJobService<TestError>>();

    private static async Task<LongPollingJobInfoDTO<TestError, int, string, T>> run<T>(WebApplication app,
        Func<int, CancellationToken, Task<T>> work, TimeSpan? timeout = null)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await jobs(scope).StartLambdaJob("test", 1, (n, _, cancel, _, _) => work(n, cancel), timeout, TimeSpan.FromSeconds(10));
    }

    private static Task<LongPollingJobInfoDTO<TestError, int, string, int>> startEndless(AsyncServiceScope scope) =>
        jobs(scope).StartLambdaJob("endless", 1, async (n, _, cancel, _, _) =>
        {
            await Task.Delay(Timeout.Infinite, cancel);
            return n;
        }, customJobHoldbackTime: TimeSpan.Zero);

    private Task<WebApplication> start(TimeSpan? cancelWatch = null, TestLog? log = null, ICache? cache = null, AtTheEnd? atTheEnd = null) => TestApp.StartAsync(b =>
    {
        b.AddTestControllers();
        b.Services.AddDbContext<LibraryDbContext>(o =>
        {
            o.UseSqlite(_library.ConnectionString);
            LibraryDbContext.Configure(o);
            if (atTheEnd != null)
                o.AddInterceptors(atTheEnd);
        });
        b.Services.Common().Cache.AddMemoryCache();
        if (cache != null)
            b.Services.AddSingleton(cache);
        b.Services.Common().AddLongPollingJobs<TestError, LibraryDbContext>(s =>
        {
            s.InstanceId = _ => "node-1";
            s.DelayDuration = TimeSpan.FromMilliseconds(20);
            s.CacheOptions = useCache ? CacheOptions.WithAbsoluteExpirationRelativeToNow(TimeSpan.FromMinutes(1)) : null;
            s.CancelWatchInterval = cancelWatch;
        });
    }, _ => { }, log: log);
}
