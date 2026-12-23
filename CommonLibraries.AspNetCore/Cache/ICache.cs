using CommonLibraries.AspNetCore.Cache;

namespace CommonLibraries;

/// <summary>
/// A cache for objects that can be written as JSON. Every read returns a new copy, so changing one does not change the cache.
/// Null is never stored: a value that could not be created is asked for again the next time.
/// </summary>
public interface ICache
{
    /// <summary>The stored value, or a new one from <paramref name="create"/>, which is then stored.</summary>
    /// <param name="key">The name of the value.</param>
    /// <param name="create">Creates the value, and sets how long it is kept. Several callers may create it at the same time.</param>
    /// <param name="cancelToken">Cancels the calls to the cache.</param>
    Task<T?> GetOrCreateAsync<T>(string key, Func<CacheOptions, Task<T?>> create, CancellationToken cancelToken = default) where T : class, new();

    /// <inheritdoc cref="GetOrCreateAsync{T}(string,Func{CacheOptions,Task{T}},CancellationToken)" />
    Task<T[]?> GetOrCreateAsync<T>(string key, Func<CacheOptions, Task<T[]?>> create, CancellationToken cancelToken = default);

    /// <summary>The stored value, or null.</summary>
    Task<T?> GetAsync<T>(string key, CancellationToken cancelToken = default) where T : class, new();

    /// <summary>The stored array, or null.</summary>
    Task<T[]?> GetArrayAsync<T>(string key, CancellationToken cancelToken = default);

    /// <summary>Stores a value.</summary>
    Task SetAsync<T>(string key, T value, CacheOptions options, CancellationToken cancelToken = default) where T : class, new();

    /// <summary>Stores an array.</summary>
    Task SetAsync<T>(string key, T[] value, CacheOptions options, CancellationToken cancelToken = default);

    /// <summary>Removes a value, if there is one.</summary>
    Task RemoveAsync(string key, CancellationToken cancelToken = default);

    /// <summary>Checks the connection and creates the table when there is none. Call it once at the start.</summary>
    Task InitializeAsync(CancellationToken cancelToken = default);
}
