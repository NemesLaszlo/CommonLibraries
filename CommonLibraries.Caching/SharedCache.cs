using CommonLibraries.AspNetCore.Cache;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Caching;

/// <summary>An <see cref="ICache"/> outside the process, which several servers can share.</summary>
internal class SharedCache(IDistributedCache cache, ILogger<SharedCache> log) : JsonCache
{
    // Without a limit the database caches would apply a sliding one of 20 minutes.
    private static readonly TimeSpan longestLife = TimeSpan.FromDays(365);

    /// <inheritdoc />
    public override async Task InitializeAsync(CancellationToken cancelToken = default)
    {
        try
        {
            await cache.GetAsync("connection-check", cancelToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException($"The cache does not answer ({cache.GetType().Name}).", ex);
        }
    }

    /// <inheritdoc />
    public override Task RemoveAsync(string key, CancellationToken cancelToken = default) => cache.RemoveAsync(key, cancelToken);

    /// <inheritdoc />
    protected override Task<string?> ReadAsync(string key, CancellationToken cancelToken) => cache.GetStringAsync(key, cancelToken);

    /// <inheritdoc />
    protected override Task WriteAsync(string key, string json, CacheOptions options, CancellationToken cancelToken)
    {
        var entry = options.ToDistributed();
        if (entry.AbsoluteExpiration == null && entry.AbsoluteExpirationRelativeToNow == null && entry.SlidingExpiration == null)
            entry.AbsoluteExpirationRelativeToNow = longestLife;
        return cache.SetStringAsync(key, json, entry, cancelToken);
    }

    /// <inheritdoc />
    protected override void OnUnreadable(string key, Exception exception) =>
        log.LogWarning(exception, "The cached value {Key} could not be read and is created again", key);
}
