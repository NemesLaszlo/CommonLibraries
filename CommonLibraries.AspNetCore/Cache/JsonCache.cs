namespace CommonLibraries.AspNetCore.Cache;

/// <summary>Base class of an <see cref="ICache"/> that stores JSON texts.</summary>
public abstract class JsonCache : ICache
{
    /// <summary>The stored text, or null.</summary>
    protected abstract Task<string?> ReadAsync(string key, CancellationToken cancelToken);

    /// <summary>Stores a text.</summary>
    protected abstract Task WriteAsync(string key, string json, CacheOptions options, CancellationToken cancelToken);

    /// <summary>Called when a stored text cannot be read as the expected type, for example after an update. It counts as missing.</summary>
    protected virtual void OnUnreadable(string key, Exception exception)
    {
    }

    /// <inheritdoc />
    public abstract Task RemoveAsync(string key, CancellationToken cancelToken = default);

    /// <inheritdoc />
    public virtual Task InitializeAsync(CancellationToken cancelToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<T?> GetAsync<T>(string key, CancellationToken cancelToken = default) where T : class, new() => get<T>(key, cancelToken);

    /// <inheritdoc />
    public Task<T[]?> GetArrayAsync<T>(string key, CancellationToken cancelToken = default) => get<T[]>(key, cancelToken);

    /// <inheritdoc />
    public Task SetAsync<T>(string key, T value, CacheOptions options, CancellationToken cancelToken = default) where T : class, new() =>
        WriteAsync(key, value.ToJson(), options, cancelToken);

    /// <inheritdoc />
    public Task SetAsync<T>(string key, T[] value, CacheOptions options, CancellationToken cancelToken = default) =>
        WriteAsync(key, value.ToJson(), options, cancelToken);

    /// <inheritdoc />
    public Task<T?> GetOrCreateAsync<T>(string key, Func<CacheOptions, Task<T?>> create, CancellationToken cancelToken = default)
        where T : class, new() => getOrCreate(key, create, cancelToken);

    /// <inheritdoc />
    public Task<T[]?> GetOrCreateAsync<T>(string key, Func<CacheOptions, Task<T[]?>> create, CancellationToken cancelToken = default) =>
        getOrCreate(key, create, cancelToken);

    private async Task<T?> get<T>(string key, CancellationToken cancelToken) where T : class
    {
        var json = await ReadAsync(key, cancelToken);
        if (json == null)
            return null;
        try
        {
            return json.FromJson<T>();
        }
        catch (System.Text.Json.JsonException ex)
        {
            OnUnreadable(key, ex);
            return null;
        }
    }

    private async Task<T?> getOrCreate<T>(string key, Func<CacheOptions, Task<T?>> create, CancellationToken cancelToken) where T : class
    {
        if (await get<T>(key, cancelToken) is { } stored)
            return stored;
        var options = new CacheOptions();
        var created = await create(options);
        if (created != null)
            await WriteAsync(key, created.ToJson(), options, cancelToken);
        return created;
    }
}
