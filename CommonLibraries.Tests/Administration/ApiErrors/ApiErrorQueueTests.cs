using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Services.ApiErrors;
using CommonLibraries.Administration.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.ApiErrors;

public class ApiErrorQueueTests
{
    private static readonly Guid ada = Guid.NewGuid();

    private TestClock _clock = null!;

    [SetUp]
    public void Start()
    {
        // Early in a minute, so that no test runs into the next one.
        _clock = new TestClock();
        _clock.Ahead = TimeSpan.FromSeconds(62 - _clock.GetUtcNow().Second);
    }

    private ApiErrorQueue queue(int maxPerMinute = 60) => new(Options.Create(new ApiErrorSettings { MaxPerMinute = maxPerMinute }), _clock);

    [Test]
    public void Only_so_many_errors_have_room_in_a_minute()
    {
        var errors = queue();
        Assert.That(Enumerable.Range(0, 200).Count(_ => errors.HasRoomFor(null)), Is.EqualTo(60));
        Assert.That(errors.LostInLastHour(), Is.EqualTo(140));
        _clock.Ahead += TimeSpan.FromMinutes(1);
        Assert.That(Enumerable.Range(0, 200).Count(_ => errors.HasRoomFor(null)), Is.EqualTo(60));
    }

    [Test]
    public void One_account_gets_a_third()
    {
        var errors = queue();
        Assert.That(Enumerable.Range(0, 200).Count(_ => errors.HasRoomFor(ada)), Is.EqualTo(20));
        Assert.That(Enumerable.Range(0, 200).Count(_ => errors.HasRoomFor(Guid.NewGuid())), Is.EqualTo(40));
        _clock.Ahead += TimeSpan.FromMinutes(1);
        Assert.That(errors.HasRoomFor(ada), Is.True);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void A_small_limit_still_has_room_for_an_account(int maxPerMinute) => Assert.That(queue(maxPerMinute).HasRoomFor(ada), Is.True);

    [Test]
    public void Many_threads_get_no_more_than_one()
    {
        var (errors, taken) = (queue(), 0);
        System.Threading.Tasks.Parallel.For(0, 5000, _ =>
        {
            if (errors.HasRoomFor(null))
                Interlocked.Increment(ref taken);
        });
        Assert.That((taken, errors.LostInLastHour()), Is.EqualTo((60, 4940L)));
    }

    [Test]
    public void A_full_queue_counts_and_does_not_wait()
    {
        var errors = queue();
        for (var i = 0; i < ApiErrorQueue.Capacity + 5; i++)
            errors.Add(new ApiError());
        Assert.That((errors.Reader.Count, errors.LostInLastHour()), Is.EqualTo((ApiErrorQueue.Capacity, 5L)));
    }

    [Test]
    public void Lost_errors_count_for_an_hour()
    {
        var errors = queue();
        errors.CountLost(3);
        _clock.Ahead += TimeSpan.FromMinutes(59);
        errors.CountLost(4);
        Assert.That(errors.LostInLastHour(), Is.EqualTo(7));
        _clock.Ahead += TimeSpan.FromMinutes(1);
        Assert.That(errors.LostInLastHour(), Is.EqualTo(4));
        errors.CountLost(1);
        Assert.That(errors.LostInLastHour(), Is.EqualTo(5), "in the same place as the first three");
        _clock.Ahead += TimeSpan.FromDays(1);
        Assert.That((errors.LostInLastHour(), errors.TakeLost(), errors.TakeLost()), Is.EqualTo((0L, 8L, 0L)));
    }
}
