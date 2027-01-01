namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A clock that stands still, except when somebody waits: then it moves on by that time, and the wait is over at once.</summary>
internal sealed class InstantClock : TimeProvider
{
    private long _ticks;

    /// <summary>How long it has run.</summary>
    public TimeSpan Elapsed => new(Interlocked.Read(ref _ticks));

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Advance(TimeSpan time) => Interlocked.Add(ref _ticks, time.Ticks);

    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Advance(dueTime);
        return System.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }
}
