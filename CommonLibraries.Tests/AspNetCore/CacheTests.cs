using CommonLibraries.AspNetCore.Cache;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.AspNetCore;

/// <summary>What every cache has to do. The tests of the shared caches run the same checks on real servers.</summary>
internal static class CacheChecks
{
    public static async Task CheckAsync(ICache cache)
    {
        await cache.InitializeAsync();
        await cache.InitializeAsync();
        var key = $"test-{Guid.NewGuid()}";
        var options = CacheOptions.WithAbsoluteExpirationRelativeToNow(TimeSpan.FromMinutes(1));

        Assert.That(await cache.GetAsync<Author>(key), Is.Null);
        await cache.SetAsync(key, new Author { Name = "Ada" }, options);
        var read = await cache.GetAsync<Author>(key);
        Assert.That(read?.Name, Is.EqualTo("Ada"));
        read!.Name = "changed";
        Assert.That((await cache.GetAsync<Author>(key))?.Name, Is.EqualTo("Ada"), "a copy");

        await cache.SetAsync(key, [1, 2, 3], options);
        Assert.That(await cache.GetArrayAsync<int>(key), Is.EqualTo([1, 2, 3]));
        Assert.That(await cache.GetAsync<Author>(key), Is.Null, "another type counts as missing");
        await cache.RemoveAsync(key);
        await cache.RemoveAsync(key);
        Assert.That(await cache.GetArrayAsync<int>(key), Is.Null);

        var created = 0;
        Task<Author?> create(CacheOptions o) => Task.FromResult(created++ == 0 ? null : new Author { Name = "Grace" });
        Assert.That(await cache.GetOrCreateAsync<Author>(key, create), Is.Null);
        Assert.That((await cache.GetOrCreateAsync<Author>(key, create))?.Name, Is.EqualTo("Grace"), "null was not stored");
        await cache.GetOrCreateAsync<Author>(key, create);
        Assert.That(created, Is.EqualTo(2));

        await cache.SetAsync(key, [1], CacheOptions.WithAbsoluteExpirationRelativeToNow(TimeSpan.FromSeconds(1)));
        await Task.Delay(1200);
        Assert.That(await cache.GetArrayAsync<int>(key), Is.Null, "expired");
        await cache.RemoveAsync(key);
    }
}

public class CacheTests
{
    private static ServiceProvider build(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => $"CacheSettings:{s.Key}", s => (string?)s.Value)).Build();
        var services = new ServiceCollection().AddLogging();
        services.Common().Cache.AddCache(configuration);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task Memory_is_the_default()
    {
        await using var services = build();
        await CacheChecks.CheckAsync(services.GetRequiredService<ICache>());
    }

    [Test]
    public async Task The_size_of_the_memory_cache_can_be_limited()
    {
        await using var services = build(("InMemoryCacheSettings:MaxCacheSize", "1kb"));
        var cache = services.GetRequiredService<ICache>();
        await cache.SetAsync("small", [1], new CacheOptions());
        await cache.SetAsync("large", new string[] { new('x', 2000) }, new CacheOptions());
        Assert.That(await cache.GetArrayAsync<int>("small"), Is.EqualTo([1]));
        Assert.That(await cache.GetArrayAsync<string>("large"), Is.Null);
    }

    [Test]
    public async Task No_cache_creates_every_time()
    {
        await using var services = build(("Type", "None"));
        var cache = services.GetRequiredService<ICache>();
        await cache.SetAsync("a", [1], new CacheOptions());
        Assert.That(await cache.GetArrayAsync<int>("a"), Is.Null);
    }

    [TestCase("Redis", "RedisCacheSettings:Configuration")]
    [TestCase("SqlServer", "SqlServerCacheSettings:ConnectionString")]
    [TestCase("Postgres", "PostgresCacheSettings:ConnectionString")]
    [TestCase("MySql", "MySqlCacheSettings:ConnectionString")]
    public void A_missing_setting_is_named(string type, string setting) =>
        Assert.That(() => build(("Type", type)), Throws.InvalidOperationException.With.Message.Contains(setting));

    [Test]
    public void Cloned_options_keep_everything()
    {
        var source = new CacheOptions { SlidingExpiration = TimeSpan.FromSeconds(1), Priority = Microsoft.Extensions.Caching.Memory.CacheItemPriority.High };
        var clone = new CacheOptions();
        clone.CloneFrom(source);
        Assert.That(clone.ToMemory(5).Priority, Is.EqualTo(source.Priority));
        Assert.That(clone.ToDistributed().SlidingExpiration, Is.EqualTo(source.SlidingExpiration));
    }
}
