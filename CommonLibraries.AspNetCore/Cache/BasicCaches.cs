using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace CommonLibraries.AspNetCore.Cache;

/// <summary>Keeps the values in the memory of this process.</summary>
public sealed class InMemoryCache(IMemoryCache cache) : JsonCache
{
    /// <inheritdoc />
    public override Task RemoveAsync(string key, CancellationToken cancelToken = default)
    {
        cache.Remove(key);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task<string?> ReadAsync(string key, CancellationToken cancelToken) => Task.FromResult(cache.Get<string>(key));

    /// <inheritdoc />
    protected override Task WriteAsync(string key, string json, CacheOptions options, CancellationToken cancelToken)
    {
        cache.Set(key, json, options.ToMemory(Encoding.Unicode.GetByteCount(json)));
        return Task.CompletedTask;
    }
}

/// <summary>Stores nothing: every value is created again.</summary>
public sealed class NoCache : JsonCache
{
    /// <inheritdoc />
    public override Task RemoveAsync(string key, CancellationToken cancelToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    protected override Task<string?> ReadAsync(string key, CancellationToken cancelToken) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    protected override Task WriteAsync(string key, string json, CacheOptions options, CancellationToken cancelToken) => Task.CompletedTask;
}
