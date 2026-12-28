using System.Collections.Concurrent;

namespace CommonLibraries.Accounts.Middlewares;

/// <summary>
/// Lets a warning about something that callers choose come once for each value. Anybody can send new values, so only the first 100
/// count.
/// </summary>
internal sealed class FirstTimes
{
    private const int Most = 100;

    private readonly ConcurrentDictionary<string, bool> _seen = new();

    /// <summary>True when the value is new.</summary>
    public bool IsFirst(string value) => _seen.Count < Most && _seen.TryAdd(value, true);
}
