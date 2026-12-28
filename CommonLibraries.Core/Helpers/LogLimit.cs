namespace CommonLibraries.Core.Helpers;

/// <summary>
/// Keeps a message from filling the log when it would come with every request, for example while a cache is away. Each object is for one
/// message, and each server counts for itself.
/// </summary>
/// <param name="wait">How long the message stays away after it was written.</param>
/// <param name="time">The clock.</param>
public sealed class LogLimit(TimeSpan wait, TimeProvider time)
{
    private const long Never = long.MinValue;

    private long _last = Never;

    /// <summary>True for the first caller, and for one again after the wait.</summary>
    public bool MayWrite()
    {
        var last = Interlocked.Read(ref _last);
        if (last != Never && time.GetElapsedTime(last) < wait)
            return false;

        // When several come at the same moment, only the first one still finds the old value.
        return Interlocked.CompareExchange(ref _last, time.GetTimestamp(), last) == last;
    }
}
