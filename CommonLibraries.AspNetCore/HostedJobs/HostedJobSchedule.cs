namespace CommonLibraries.AspNetCore.HostedJobs;

/// <summary>One nominal run of a hosted job.</summary>
/// <param name="Schedule">The schedule the slot was planned on.</param>
/// <param name="WallTime">The slot in the schedule's time zone: how <c>FirstRunAt</c> and the day, date and month filters are read.</param>
/// <param name="Utc">The instant the slot is due.</param>
internal sealed record HostedJobSlot(HostedJobSchedule Schedule, DateTime WallTime, DateTime Utc);

/// <summary>
/// The run times of a hosted job, from its <see cref="IntervalSettings"/> (no I/O, unit-testable).
/// <list type="bullet">
/// <item>With <c>FirstRunAt</c> and an interval below one day, day <c>d</c> holds the wall-clock slots
/// <c>d + FirstRunAt + k*Interval</c> up to the next day's <c>FirstRunAt</c>: the grid restarts at <c>FirstRunAt</c>
/// every day.</item>
/// <item>With <c>FirstRunAt</c> and an interval of one day or more, the first run is the next <c>FirstRunAt</c> and the
/// following runs are <c>Interval</c> apart in wall-clock time.</item>
/// <item>Without <c>FirstRunAt</c> the job runs at once, then every <c>Interval</c>.</item>
/// </list>
/// A schedule recreated by a settings change continues on the job's slots: the next run is never pushed to
/// "now + Interval" or to the next day's <c>FirstRunAt</c>, and the slot that last ran never runs again.
/// </summary>
internal sealed record HostedJobSchedule
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromDays(1);
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan oneDay = TimeSpan.FromDays(1);

    // Upper bound of a DST wall-clock shift (real zones use 30 min to 2 h). It only widens the wall-time window
    // searched for the next slot, so a generous value costs nothing but a few candidates.
    private static readonly TimeSpan maxWallClockShift = TimeSpan.FromHours(2);

    /// <param name="settings">The job's interval settings; null means the defaults.</param>
    /// <param name="timeZone">The zone <c>FirstRunAt</c> and the filters are read in (<see cref="TimeZoneInfo.Local"/> when null).</param>
    public HostedJobSchedule(IntervalSettings? settings, TimeZoneInfo? timeZone = null)
    {
        TimeZone = timeZone ?? TimeZoneInfo.Local;
        Interval = settings?.Interval is { } interval && interval > TimeSpan.Zero
            ? (interval < MinimumInterval ? MinimumInterval : interval)
            : DefaultInterval;
        FirstRunAt = settings?.FirstRunAt is { } firstRunAt
            ? TimeSpan.FromTicks(positiveModulo(firstRunAt.Ticks, oneDay.Ticks))
            : null;
    }

    /// <summary>The time of day of the slot grid, within [0, 1 day); null when the job runs at once and then every <see cref="Interval"/>.</summary>
    public TimeSpan? FirstRunAt { get; }

    /// <summary>The configured interval; <see cref="DefaultInterval"/> when unset or not positive, at least <see cref="MinimumInterval"/>.</summary>
    public TimeSpan Interval { get; }

    public TimeZoneInfo TimeZone { get; }

    /// <summary>
    /// The next slot to run: the first one due after both <paramref name="nowUtc"/> and <paramref name="lastRun"/>, or
    /// now for a job without <c>FirstRunAt</c> that has not run yet.
    /// </summary>
    /// <param name="nowUtc">The current time (an unspecified kind is read as UTC).</param>
    /// <param name="lastRun">The slot that last ran, planned on this schedule or on an earlier one of the same job; null when none ran yet.</param>
    public HostedJobSlot NextSlot(DateTime nowUtc, HostedJobSlot? lastRun)
    {
        nowUtc = asUtc(nowUtc);
        var notBeforeUtc = lastRun is not null && lastRun.Utc > nowUtc ? lastRun.Utc : nowUtc;

        if (FirstRunAt is not { } firstRunAt)
            return lastRun is null
                ? slotAt(nowUtc)
                : slotAt(firstPeriodAfter(lastRun.Utc, notBeforeUtc));

        return Interval >= oneDay && lastRun?.Schedule == this
            ? nextPeriodOf(lastRun, notBeforeUtc)
            : firstGridSlotAfter(firstRunAt, notBeforeUtc);
    }

    private HostedJobSlot slotAt(DateTime utc) => new(this, toWall(utc), utc);

    private DateTime firstPeriodAfter(DateTime startUtc, DateTime afterUtc)
    {
        var periods = afterUtc < startUtc ? 0 : (afterUtc - startUtc).Ticks / Interval.Ticks;
        return startUtc + TimeSpan.FromTicks((periods + 1) * Interval.Ticks);
    }

    // Interval of a day or more on an unchanged schedule: keeps the cadence of the last run in wall-clock time.
    private HostedJobSlot nextPeriodOf(HostedJobSlot lastRun, DateTime afterUtc)
    {
        // Whole elapsed periods can be skipped: with an interval of at least a day, the period before the first
        // candidate is always due before afterUtc, even across a DST shift.
        var elapsedPeriods = Math.Max(1, (afterUtc - lastRun.Utc).Ticks / Interval.Ticks);
        var wallTime = lastRun.WallTime + TimeSpan.FromTicks(elapsedPeriods * Interval.Ticks);
        while (slotInstantsUtc(wallTime).First() <= afterUtc)
            wallTime += Interval;
        return new HostedJobSlot(this, wallTime, slotInstantsUtc(wallTime).First());
    }

    private HostedJobSlot firstGridSlotAfter(TimeSpan firstRunAt, DateTime afterUtc)
    {
        // The next slot is at most one grid step (the interval, or a day) and a DST shift away in real time, and
        // its wall time can differ from afterUtc's by another shift, so this wall-time window always contains it.
        var afterWall = toWall(afterUtc);
        var reach = maxWallClockShift * 2;
        var step = Interval < oneDay ? Interval : oneDay;

        return wallSlotsBetween(firstRunAt, afterWall - reach, afterWall + step + reach)
            .SelectMany(wallTime => slotInstantsUtc(wallTime).Select(utc => new HostedJobSlot(this, wallTime, utc)))
            .Where(slot => slot.Utc > afterUtc)
            .OrderBy(slot => slot.Utc)
            .First();
    }

    /// <summary>The wall-clock slots in <c>[from, to]</c>: day <c>d</c> holds <c>d + FirstRunAt + k*Interval</c> up to the next day's anchor.</summary>
    private IEnumerable<DateTime> wallSlotsBetween(TimeSpan firstRunAt, DateTime from, DateTime to)
    {
        for (var day = (from - firstRunAt).Date; day <= (to - firstRunAt).Date; day = day.AddDays(1))
        {
            var anchor = day + firstRunAt;
            var nextAnchor = anchor.AddDays(1);
            var firstIndex = from > anchor ? (from - anchor).Ticks / Interval.Ticks : 0;
            for (var slot = anchor + TimeSpan.FromTicks(firstIndex * Interval.Ticks); slot < nextAnchor && slot <= to; slot += Interval)
            {
                if (slot >= from)
                    yield return slot;
            }
        }
    }

    /// <summary>
    /// The real instants of a wall-clock slot, earliest first. A wall time that occurs twice (autumn) is two slots on a
    /// sub-day grid, so the repeated hour keeps its runs, but one slot (the first) on a daily or longer schedule, so the
    /// job does not run twice that day. A wall time that does not exist (spring gap) uses the zone's standard offset,
    /// as <see cref="TimeZoneInfo.GetUtcOffset(DateTime)"/> does, and never throws.
    /// </summary>
    private IEnumerable<DateTime> slotInstantsUtc(DateTime wallTime)
    {
        if (!TimeZone.IsAmbiguousTime(wallTime))
            return [utcOf(wallTime, TimeZone.GetUtcOffset(wallTime))];

        var instants = TimeZone.GetAmbiguousTimeOffsets(wallTime)
            .Select(offset => utcOf(wallTime, offset))
            .OrderBy(instant => instant);
        return Interval < oneDay ? instants : instants.Take(1);
    }

    private DateTime toWall(DateTime utc) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZone), DateTimeKind.Unspecified);

    private static DateTime utcOf(DateTime wallTime, TimeSpan offset) =>
        DateTime.SpecifyKind(wallTime - offset, DateTimeKind.Utc);

    private static DateTime asUtc(DateTime time) => time.Kind switch
    {
        DateTimeKind.Utc => time,
        DateTimeKind.Local => time.ToUniversalTime(),
        _ => DateTime.SpecifyKind(time, DateTimeKind.Utc)
    };

    private static long positiveModulo(long value, long modulus) => (value % modulus + modulus) % modulus;
}
