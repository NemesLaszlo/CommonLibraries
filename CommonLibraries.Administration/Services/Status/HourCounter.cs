namespace CommonLibraries.Administration.Services.Status;

/// <summary>Counts something for the status page, and forgets what is older than an hour.</summary>
internal sealed class HourCounter(TimeProvider clock)
{
    private const int MinutesOfAnHour = 60;

    private readonly Lock _lock = new();
    private readonly (long Minute, long Count)[] _minutes = new (long, long)[MinutesOfAnHour];

    public void Add(long count)
    {
        lock (_lock)
        {
            var now = minuteNow();
            ref var minute = ref _minutes[now % MinutesOfAnHour];
            minute = (now, (minute.Minute == now ? minute.Count : 0) + count);
        }
    }

    public long Total()
    {
        lock (_lock)
        {
            var hourAgo = minuteNow() - MinutesOfAnHour;
            return _minutes.Where(m => m.Minute > hourAgo).Sum(m => m.Count);
        }
    }

    private long minuteNow() => clock.GetUtcNow().Ticks / TimeSpan.TicksPerMinute;
}
