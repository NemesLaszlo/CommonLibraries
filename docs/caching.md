# Caching

`ICache` stores objects as JSON, in memory or on a server:

```csharp
using CommonLibraries;

var book = await cache.GetOrCreateAsync($"book-{id}", async options =>
{
    options.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
    return await LoadBook(id);
});
await cache.RemoveAsync($"book-{id}");
```

- Every read returns a new object, so changing it does not change the cache.
- A class needs a constructor without parameters. For a list, use `GetArrayAsync` and an array.
- `null` is not stored: the value is created again at the next call.
- A stored value that no longer fits its class, for example after an update, counts as missing.
- Several callers may create the same value at the same time.
- In a database cache, a key has up to 449 characters. In MySQL, they must be ASCII.

## Choose it in the settings

```csharp
builder.Services.Common().Cache.AddCache(builder.Configuration);   // CommonLibraries.Caching
// at the start: checks the connection and creates the table if there is none
await app.Services.GetRequiredService<ICache>().InitializeAsync();
```

```json
"CacheSettings": {
  "Type": "Redis",
  "InMemoryCacheSettings": { "MaxCacheSize": "50mb" },
  "RedisCacheSettings": { "Configuration": "localhost:6379", "InstanceName": "store:" },
  "SqlServerCacheSettings": { "ConnectionString": "...", "Schema": "dbo", "TableName": "Cache", "ExpiredItemsDeletionInterval": "00:30:00" },
  "PostgresCacheSettings": { "ConnectionString": "...", "Schema": "public", "TableName": "cache" },
  "MySqlCacheSettings": { "ConnectionString": "...", "TableName": "cache" }
}
```

`Type` is `InMemory` (the default), `None`, `Redis`, `SqlServer`, `Postgres` or `MySql`. Only the settings of that type are
read. The [sample](../CommonLibraries.Caching/appsettings.sample.json) explains each one and has examples of the connection
strings.

On SQL Server, the schema must exist already; the table is created.

With several servers use a shared one; the memory cache of a server does not see what another one changes.

## Choose it in code

```csharp
builder.Services.Common().Cache.AddMemoryCache();                  // CommonLibraries.AspNetCore is enough
builder.Services.Common().Cache.AddRedis("localhost:6379", "store:");
```

`AddMemoryCache` can take a limit in bytes, as `MaxCacheSize` in the settings. The limit then holds for the application's
`IMemoryCache` as a whole, and storing anything else there without a size throws.

`AddSqlServer`, `AddPostgres`, `AddMySql` and `AddNoCache` are there too. For a cache of your own, derive from
`CommonLibraries.AspNetCore.Cache.JsonCache`.
