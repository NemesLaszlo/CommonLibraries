using System.Threading.Channels;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.ApiErrors;

/// <summary>
/// Holds errors in memory until <see cref="ApiErrorWriter"/> has stored them. A request never waits here: when too many come, the rest is
/// only counted.
/// </summary>
internal sealed class ApiErrorQueue(IOptions<ApiErrorSettings> settings, TimeProvider clock)
{
    public const int Capacity = 1000;

    private const int MinutesOfAnHour = 60;

    // One account with a broken page must not hide the errors of all others.
    private const int PartOfOneAccount = 3;

    private readonly int _maxPerMinute = settings.Value.MaxPerMinute;
    private readonly Channel<ApiError> _errors = Channel.CreateBounded<ApiError>(Capacity);
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, int> _ofAccounts = [];
    private readonly (long Minute, long Count)[] _lost = new (long, long)[MinutesOfAnHour];
    private long _minute;
    private int _inThisMinute;
    private long _lostSinceReport;

    public ChannelReader<ApiError> Reader => _errors.Reader;

    /// <summary>Asked before anything else is done for an error, so an error that comes a thousand times costs next to nothing.</summary>
    /// <param name="accountId">The account that sent the request, or null for a visitor.</param>
    /// <returns>False when there are enough errors in this minute. The error is counted then.</returns>
    public bool HasRoomFor(Guid? accountId)
    {
        lock (_lock)
        {
            var minute = minuteNow();
            if (minute != _minute)
            {
                (_minute, _inThisMinute) = (minute, 0);
                _ofAccounts.Clear();
            }
            var ofAccount = accountId is { } account ? _ofAccounts.GetValueOrDefault(account) : 0;
            if (_inThisMinute < _maxPerMinute && ofAccount < Math.Max(1, _maxPerMinute / PartOfOneAccount))
            {
                _inThisMinute++;
                if (accountId is { } id)
                    _ofAccounts[id] = ofAccount + 1;
                return true;
            }
        }
        CountLost(1);
        return false;
    }

    /// <summary>Hands an error to the writer. When the writer cannot keep up, the error is only counted.</summary>
    public void Add(ApiError error)
    {
        if (!_errors.Writer.TryWrite(error))
            CountLost(1);
    }

    /// <summary>Counts errors that are not in the database.</summary>
    public void CountLost(int count)
    {
        lock (_lock)
        {
            var minute = minuteNow();
            ref var lost = ref _lost[minute % MinutesOfAnHour];
            lost = (minute, (lost.Minute == minute ? lost.Count : 0) + count);
            _lostSinceReport += count;
        }
    }

    /// <summary>How many errors of the last hour are not in the database.</summary>
    public long LostInLastHour()
    {
        lock (_lock)
        {
            var hourAgo = minuteNow() - MinutesOfAnHour;
            return _lost.Where(l => l.Minute > hourAgo).Sum(l => l.Count);
        }
    }

    /// <summary>How many errors were lost since the last call.</summary>
    public long TakeLost()
    {
        lock (_lock)
        {
            var lost = _lostSinceReport;
            _lostSinceReport = 0;
            return lost;
        }
    }

    private long minuteNow() => clock.GetUtcNow().Ticks / TimeSpan.TicksPerMinute;
}
