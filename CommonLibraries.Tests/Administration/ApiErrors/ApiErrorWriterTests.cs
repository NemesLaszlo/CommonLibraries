using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.ApiErrors;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.ApiErrors;

/// <summary>An application in trouble must not get into more of it because its errors are written down.</summary>
public partial class ApiErrorWriterTests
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

    private Task<WebApplication> startAsync(TimeProvider? clock = null, IInterceptor? interceptor = null, int maxPerMinute = 10_000) =>
        AdministrationTestApp.StartAsync(_database, new() { ["Administration:ApiErrors:MaxPerMinute"] = $"{maxPerMinute}" }, log: _log, builder: b =>
        {
            if (clock != null)
                b.Services.AddSingleton(clock);
            if (interceptor != null)
                b.Services.ConfigureDbContext<AdministrationTestDbContext>(options => options.AddInterceptors(interceptor));
        });

    [Test]
    public async Task Of_a_flood_only_a_part_is_stored()
    {
        var clock = new TestClock();
        clock.Ahead = TimeSpan.FromSeconds(62 - clock.GetUtcNow().Second);
        await using var app = await startAsync(clock, maxPerMinute: 60);
        var ada = await _database.AddAccountAsync("ada");
        var cookie = await app.SignInAsync(ada.Id);
        for (var i = 0; i < 200; i++)
            Assert.That(await app.StatusOfAsync("test/failing/404", cookie), Is.EqualTo(HttpStatusCode.NotFound));
        for (var i = 0; i < 200; i++)
            Assert.That(await app.StatusOfAsync("test/failing/unexpected"), Is.EqualTo(HttpStatusCode.InternalServerError));
        var errors = await app.StoredErrorsAsync(_database);
        Assert.That((errors.Length, errors.Count(e => e.AccountId == ada.Id)), Is.EqualTo((60, 20)));

        await using var scope = app.Services.CreateAsyncScope();
        var line = (await scope.ServiceProvider.GetServices<IStatusSource>().OfType<ApiErrorStatus>().Single().GetAsync(default)).Single();
        Assert.That((line.Section, line.Name, line.Value, line.State), Is.EqualTo(("ApiErrors", "NotStoredInLastHour", "340", StatusState.Warning)));
    }

    [Test]
    public async Task A_normal_stop_stores_what_is_left()
    {
        await using var app = await startAsync();
        for (var i = 0; i < 250; i++)
            (await app.SendAsync(HttpMethod.Get, "test/failing/500")).Dispose();
        await app.StopAsync();
        await using var db = _database.Open();
        Assert.That(await db.ApiErrors.CountAsync(), Is.EqualTo(250));
    }

    [Test]
    public async Task Without_its_table_the_answers_are_the_same()
    {
        await using var app = await startAsync();
        var expected = await answerAsync(app);
        await using (var db = _database.Open())
            await db.Database.ExecuteSqlRawAsync("DROP TABLE ApiErrors");
        for (var i = 0; i < 50; i++)
            Assert.That(await answerAsync(app), Is.EqualTo(expected));
        var queue = app.Services.GetRequiredService<ApiErrorQueue>();
        await untilAsync(() => queue.LostInLastHour() > 0);
        await app.StopAsync();
        Assert.That(queue.LostInLastHour(), Is.InRange(50, 51));
        Assert.That(reports().Matches(_log.Text).Sum(m => int.Parse(m.Groups[1].Value)), Is.EqualTo(queue.LostInLastHour()));
        Assert.That(_log.Text, Does.Contain("because the database did not take them"));

        static async Task<string> answerAsync(WebApplication app)
        {
            using var response = await app.SendAsync(HttpMethod.Get, "test/failing/unexpected");
            return $"{response.StatusCode} {requestId().Replace(await response.Content.ReadAsStringAsync(), "")}";
        }
    }

    [Test]
    public async Task No_answer_waits_for_a_database_that_hangs()
    {
        var hanging = new HangingInserts();
        await using var app = await startAsync(interceptor: hanging);
        for (var i = 0; i < ApiErrorQueue.Capacity + 200; i++)
            (await app.SendAsync(HttpMethod.Get, "test/failing/500")).Dispose();
        await hanging.Started;
        Assert.That(app.Services.GetRequiredService<ApiErrorQueue>().Reader.Count, Is.EqualTo(ApiErrorQueue.Capacity), "waiting in memory");
        var time = Stopwatch.StartNew();
        await app.StopAsync();
        Assert.That(time.Elapsed, Is.LessThan(TimeSpan.FromSeconds(15)));
        Assert.That(app.Services.GetRequiredService<ApiErrorQueue>().LostInLastHour(), Is.EqualTo(ApiErrorQueue.Capacity + 200), "all are counted");
    }

    [Test]
    public async Task A_database_that_is_away_is_not_asked_for_each_error()
    {
        var failing = new FailingInserts();
        await using var app = await startAsync(interceptor: failing);
        var watch = Stopwatch.StartNew();
        // Not more than the queue holds, or the last one would be lost.
        for (var i = 0; i < 100; i++)
        {
            (await app.SendAsync(HttpMethod.Get, "test/failing/500")).Dispose();
            await Task.Delay(20);
        }
        // One at the start and one after each pause of 5 seconds. A busy computer may need longer than one for the requests.
        Assert.That(failing.Count, Is.InRange(1, 1 + (int)(watch.Elapsed.TotalSeconds / 5)));
        failing.IsAway = false;
        Assert.That(await app.StoredErrorsAsync(_database), Is.Not.Empty, "the errors that came later");
    }

    [Test]
    public async Task Lost_errors_are_one_line_in_a_minute()
    {
        await using var app = await startAsync(new FastClock());
        var queue = app.Services.GetRequiredService<ApiErrorQueue>();
        for (var i = 0; i < 1000; i++)
            queue.CountLost(1);
        await untilAsync(() => reports().Matches(_log.Text).Sum(m => int.Parse(m.Groups[1].Value)) == 1000);
        await Task.Delay(FastClock.Minute * 3);
        Assert.That(reports().Count(_log.Text), Is.LessThanOrEqualTo(2), "two when a minute ended in between");
        Assert.That(_log.Text, Does.Contain("because too many came in a minute"));
    }

    private static async Task untilAsync(Func<bool> condition)
    {
        for (var i = 0; !condition(); i++)
        {
            Assert.That(i, Is.LessThan(300), "tenths of a second");
            await Task.Delay(100);
        }
    }

    [GeneratedRegex(@"Warning: (\d+) errors of the API are not on the page")]
    private static partial Regex reports();

    [GeneratedRegex("\"requestId\":\"[^\"]*\"")]
    private static partial Regex requestId();

    /// <summary>The real time, but its timers think that a minute is over after a fifth of a second.</summary>
    private sealed class FastClock : TimeProvider
    {
        public static readonly TimeSpan Minute = TimeSpan.FromMilliseconds(200);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, faster(dueTime), faster(period));

        private static TimeSpan faster(TimeSpan time) => time == TimeSpan.FromMinutes(1) ? Minute : time;
    }

    /// <summary>A database that takes no errors.</summary>
    private sealed class FailingInserts : DbCommandInterceptor
    {
        private int _count;

        public bool IsAway { get; set; } = true;

        public int Count => _count;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) => check(command, result);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default) => check(command, result);

        private ValueTask<T> check<T>(DbCommand command, T result)
        {
            if (!IsAway || !isInsert(command))
                return ValueTask.FromResult(result);
            Interlocked.Increment(ref _count);
            throw new IOException("The database is away.");
        }
    }

    /// <summary>A database that takes a connection and then says nothing.</summary>
    private sealed class HangingInserts : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _started = new();

        public Task Started => _started.Task;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) => hangAsync(command, result, cancellationToken);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default) => hangAsync(command, result, cancellationToken);

        private async ValueTask<T> hangAsync<T>(DbCommand command, T result, CancellationToken cancelToken)
        {
            if (!isInsert(command))
                return result;
            _started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancelToken);
            return result;
        }
    }

    private static bool isInsert(DbCommand command) => command.CommandText.Contains($"INSERT INTO \"{nameof(ApiError)}s\"");
}
