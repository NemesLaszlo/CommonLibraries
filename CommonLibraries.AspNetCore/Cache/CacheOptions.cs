using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;

namespace CommonLibraries.AspNetCore.Cache;

/// <summary>How long a value is kept. Without any limit it stays until it is removed or the memory is needed.</summary>
public class CacheOptions
{
    /// <summary>The value is dropped at this time.</summary>
    public DateTimeOffset? AbsoluteExpiration { get; set; }

    /// <summary>The value is dropped this long after it was stored.</summary>
    public TimeSpan? AbsoluteExpirationRelativeToNow { get; set; }

    /// <summary>The value is dropped when nobody read it for this long.</summary>
    public TimeSpan? SlidingExpiration { get; set; }

    /// <summary>What to drop first when the memory is full. Only the memory cache uses it.</summary>
    public CacheItemPriority Priority { get; set; } = CacheItemPriority.Normal;

    /// <summary>Keeps a value until a point in time.</summary>
    public static CacheOptions WithAbsoluteExpiration(DateTimeOffset time) => new() { AbsoluteExpiration = time };

    /// <summary>Keeps a value for a time.</summary>
    public static CacheOptions WithAbsoluteExpirationRelativeToNow(TimeSpan time) => new() { AbsoluteExpirationRelativeToNow = time };

    /// <summary>Keeps a value as long as it is read.</summary>
    public static CacheOptions WithSlidingExpiration(TimeSpan time) => new() { SlidingExpiration = time };

    /// <summary>Takes over all settings of another one.</summary>
    public void CloneFrom(CacheOptions other)
    {
        AbsoluteExpiration = other.AbsoluteExpiration;
        AbsoluteExpirationRelativeToNow = other.AbsoluteExpirationRelativeToNow;
        SlidingExpiration = other.SlidingExpiration;
        Priority = other.Priority;
    }

    /// <summary>The settings in the form of a distributed cache.</summary>
    public DistributedCacheEntryOptions ToDistributed() => new()
    {
        AbsoluteExpiration = AbsoluteExpiration,
        AbsoluteExpirationRelativeToNow = AbsoluteExpirationRelativeToNow,
        SlidingExpiration = SlidingExpiration
    };

    /// <summary>The settings in the form of the memory cache.</summary>
    /// <param name="size">The size of the value, which counts towards the limit of the cache.</param>
    public MemoryCacheEntryOptions ToMemory(long size) => new()
    {
        AbsoluteExpiration = AbsoluteExpiration,
        AbsoluteExpirationRelativeToNow = AbsoluteExpirationRelativeToNow,
        SlidingExpiration = SlidingExpiration,
        Priority = Priority,
        Size = size
    };
}
