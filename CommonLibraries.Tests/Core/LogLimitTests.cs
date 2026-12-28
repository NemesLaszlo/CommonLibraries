using CommonLibraries.Core.Helpers;
using CommonLibraries.Tests.Infrastructure;

namespace CommonLibraries.Tests.Core;

public class LogLimitTests
{
    /// <summary>Calls <see cref="Meanwhile"/> while somebody reads the time, once.</summary>
    private sealed class InterruptedClock : TimeProvider
    {
        public Action? Meanwhile { get; set; }

        public override long GetTimestamp()
        {
            var meanwhile = Meanwhile;
            Meanwhile = null;
            meanwhile?.Invoke();
            return base.GetTimestamp();
        }
    }

    [Test]
    public void One_message_is_written_until_the_wait_is_over()
    {
        var clock = new TestClock();
        var limit = new LogLimit(TimeSpan.FromHours(1), clock);
        Assert.That((limit.MayWrite(), limit.MayWrite()), Is.EqualTo((true, false)));
        clock.Ahead += TimeSpan.FromMinutes(59);
        Assert.That(limit.MayWrite(), Is.False);
        clock.Ahead += TimeSpan.FromMinutes(1);
        Assert.That((limit.MayWrite(), limit.MayWrite()), Is.EqualTo((true, false)));
    }

    [Test]
    public void Of_two_at_the_same_moment_one_writes()
    {
        var clock = new InterruptedClock();
        var limit = new LogLimit(TimeSpan.FromHours(1), clock);
        var second = false;
        clock.Meanwhile = () => second = limit.MayWrite();
        var first = limit.MayWrite();
        Assert.That((first, second), Is.EqualTo((false, true)));
    }
}
