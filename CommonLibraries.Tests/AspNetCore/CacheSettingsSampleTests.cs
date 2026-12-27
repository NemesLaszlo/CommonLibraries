using CommonLibraries.AspNetCore.Cache;
using CommonLibraries.Caching;
using CommonLibraries.Tests.Infrastructure;
using Community.Microsoft.Extensions.Caching.PostgreSql;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.SqlServer;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pomelo.Extensions.Caching.MySql;

namespace CommonLibraries.Tests.AspNetCore;

/// <summary>Applications copy from CommonLibraries.Caching/appsettings.sample.json, so it has to say what the code does.</summary>
public class CacheSettingsSampleTests
{
    private static readonly SettingsSample sample = SettingsSample.Of("CommonLibraries.Caching");

    private static ServiceProvider start(IConfiguration configuration)
    {
        var services = new ServiceCollection().AddLogging();
        services.Common().Cache.AddCache(configuration);
        return services.BuildServiceProvider();
    }

    private static ServiceProvider start(CacheType type, params (string Name, string? Value)[] settings) => start(new ConfigurationBuilder()
        .AddInMemoryCollection(settings.Select(s => KeyValuePair.Create($"CacheSettings:{type}CacheSettings:{s.Name}", s.Value))
            .Append(KeyValuePair.Create("CacheSettings:Type", (string?)$"{type}"))).Build());

    private static T optionsOf<T>(ServiceProvider services) where T : class => services.GetRequiredService<IOptions<T>>().Value;

    [Test]
    public void The_file_has_every_setting_with_its_default_and_an_explanation() =>
        sample.CheckAgainst([.. Setting.AllOf(new CacheSettings(), CacheSettings.Section)], CacheSettings.Section);

    [Test]
    public void The_file_as_it_is_gives_a_cache_in_memory()
    {
        using var services = start(sample.Configuration);
        Assert.That(services.GetRequiredService<ICache>(), Is.InstanceOf<InMemoryCache>());
        Assert.That(optionsOf<MemoryCacheOptions>(services).SizeLimit, Is.Null);
    }

    [Test]
    public void Every_setting_of_the_file_is_read()
    {
        var read = new CacheSettings();
        using (var services = start(CacheType.InMemory, ("MaxCacheSize", "15kb")))
            read.InMemoryCacheSettings.MaxCacheSize = $"{optionsOf<MemoryCacheOptions>(services).SizeLimit / 1024}kb";
        using (var services = start(CacheType.Redis, ("Configuration", "server"), ("InstanceName", "name")))
        {
            var redis = optionsOf<RedisCacheOptions>(services);
            (read.RedisCacheSettings.Configuration, read.RedisCacheSettings.InstanceName) = (redis.Configuration, redis.InstanceName);
        }
        using (var services = start(CacheType.SqlServer, ("ConnectionString", "server"), ("Schema", "schema"), ("TableName", "table"),
            ("ExpiredItemsDeletionInterval", "01:00:00")))
        {
            var sqlServer = optionsOf<SqlServerCacheOptions>(services);
            (read.SqlServerCacheSettings.ConnectionString, read.SqlServerCacheSettings.Schema, read.SqlServerCacheSettings.TableName,
                read.SqlServerCacheSettings.ExpiredItemsDeletionInterval) =
                (sqlServer.ConnectionString, sqlServer.SchemaName, sqlServer.TableName, sqlServer.ExpiredItemsDeletionInterval);
        }
        using (var services = start(CacheType.Postgres, ("ConnectionString", "server"), ("Schema", "schema"), ("TableName", "table")))
        {
            var postgres = optionsOf<PostgreSqlCacheOptions>(services);
            (read.PostgresCacheSettings.ConnectionString, read.PostgresCacheSettings.Schema, read.PostgresCacheSettings.TableName) =
                (postgres.ConnectionString, postgres.SchemaName, postgres.TableName);
        }
        using (var services = start(CacheType.MySql, ("ConnectionString", "Database=server"), ("TableName", "table")))
        {
            var mySql = optionsOf<MySqlCacheOptions>(services);
            (read.MySqlCacheSettings.ConnectionString, read.MySqlCacheSettings.TableName) = (mySql.SchemaName, mySql.TableName);
        }

        var expected = new Dictionary<string, object>
        {
            ["MaxCacheSize"] = "15kb",
            ["Configuration"] = "server",
            ["InstanceName"] = "name",
            ["ConnectionString"] = "server",
            ["Schema"] = "schema",
            ["TableName"] = "table",
            ["ExpiredItemsDeletionInterval"] = TimeSpan.FromHours(1),
            ["Type"] = CacheType.InMemory
        };
        Assert.Multiple(() =>
        {
            foreach (var setting in Setting.AllOf(read, CacheSettings.Section))
                Assert.That(setting.Value, Is.EqualTo(expected[setting.Key.Split(':')[^1]]), setting.Key);
        });
    }

    [TestCase(null)]
    [TestCase("")]
    public void An_empty_setting_gives_the_default(string? empty)
    {
        using var sqlServer = start(CacheType.SqlServer, ("ConnectionString", "server"), ("Schema", empty), ("TableName", "table"),
            ("ExpiredItemsDeletionInterval", empty));
        using var postgres = start(CacheType.Postgres, ("ConnectionString", "server"), ("Schema", empty), ("TableName", "table"));
        Assert.Multiple(() =>
        {
            Assert.That(optionsOf<SqlServerCacheOptions>(sqlServer).SchemaName, Is.EqualTo("dbo"));
            Assert.That(optionsOf<SqlServerCacheOptions>(sqlServer).ExpiredItemsDeletionInterval, Is.Null, "the package takes 30 minutes");
            Assert.That(optionsOf<PostgreSqlCacheOptions>(postgres).SchemaName, Is.EqualTo("public"));
        });
    }

    [Test]
    public void A_mistake_in_the_settings_of_another_cache_does_not_matter() =>
        Assert.That(() => start(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CacheSettings:Type"] = "None",
            ["CacheSettings:SqlServerCacheSettings:ExpiredItemsDeletionInterval"] = "often"
        }).Build()).Dispose(), Throws.Nothing);
}
