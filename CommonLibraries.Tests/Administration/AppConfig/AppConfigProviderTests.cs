using CommonLibraries.Administration.Models.AppConfig;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>How the saved settings get into the configuration of an application.</summary>
public class AppConfigProviderTests
{
    private const string PerDay = "DeliverySettings:PerDay";

    private static (ConfigurationManager Configuration, AppConfigProvider Source, IOptionsMonitor<DeliverySettings> Options) build(string? inFile = null)
    {
        var configuration = new ConfigurationManager();
        if (inFile != null)
            configuration.AddInMemoryCollection([KeyValuePair.Create(PerDay, (string?)inFile)]);
        var services = new ServiceCollection();
        services.AddOptions<DeliverySettings>().Bind(configuration.GetSection(DeliverySettings.Section));
        return (configuration, new AppConfigProvider(configuration), services.BuildServiceProvider().GetRequiredService<IOptionsMonitor<DeliverySettings>>());
    }

    private static Dictionary<string, string> valuesOf(string perDay) => new() { [PerDay] = perDay };

    [Test]
    public void A_source_that_is_added_while_the_application_runs_wins_and_reaches_the_options()
    {
        var (_, source, options) = build("7");
        Assert.That(options.CurrentValue.PerDay, Is.EqualTo(7));
        source.Join();
        Assert.That(options.CurrentValue.PerDay, Is.EqualTo(7), "it has no values yet");
        source.Replace(valuesOf("8"));
        Assert.That(options.CurrentValue.PerDay, Is.EqualTo(8));
        source.Replace(valuesOf("9"));
        Assert.That(options.CurrentValue.PerDay, Is.EqualTo(9));
        source.Replace(new Dictionary<string, string>());
        Assert.That(options.CurrentValue.PerDay, Is.EqualTo(7));
    }

    [Test]
    public void The_values_stay_when_the_application_changes_its_sources()
    {
        var (configuration, source, options) = build();
        source.Join();
        source.Replace(valuesOf("8"));
        // The configuration makes all providers anew.
        ((IConfigurationBuilder)configuration).Sources.Insert(0, new Microsoft.Extensions.Configuration.Memory.MemoryConfigurationSource
        {
            InitialData = [KeyValuePair.Create(PerDay, (string?)"3"), KeyValuePair.Create("DeliverySettings:Carrier", (string?)"Bike")]
        });
        Assert.That((options.CurrentValue.PerDay, options.CurrentValue.Carrier), Is.EqualTo((8, "Bike")));
        source.Replace(valuesOf("9"));
        Assert.That(options.CurrentValue.PerDay, Is.EqualTo(9));
        Assert.That(source.Others[PerDay], Is.EqualTo("3"));
    }

    [Test]
    public void The_others_have_the_values_without_the_saved_ones()
    {
        var (configuration, source, _) = build("7");
        source.Join();
        source.Replace(new Dictionary<string, string> { [PerDay] = "8", ["DeliverySettings:Carrier"] = "Bike" });
        Assert.That(configuration[PerDay], Is.EqualTo("8"));
        Assert.That(source.Others[PerDay], Is.EqualTo("7"));
        Assert.That(source.Others.GetSection(DeliverySettings.Section).GetChildren().Select(c => c.Key), Is.EqualTo(["PerDay"]));
        configuration.AddInMemoryCollection([KeyValuePair.Create("DeliverySettings:Countries:0", (string?)"HU")]);
        Assert.That(source.Others.GetSection(DeliverySettings.Section).Get<DeliverySettings>()!.Countries, Is.EqualTo(["HU"]), "a source that came later");
    }

    [TestCase(true, 8)]
    [TestCase(false, 7)]
    public async Task A_saved_value_wins_over_the_environment_unless_it_is_switched_off(bool useStored, int expected)
    {
        var prefix = $"TEST_{Guid.NewGuid():N}_";
        Environment.SetEnvironmentVariable($"{prefix}DeliverySettings__PerDay", "7");
        try
        {
            await using var database = new AdministrationDatabase();
            await database.StoreAsync((PerDay, "8"));
            var log = new TestLog();
            await using var app = await AppConfigTestApp.StartAsync(database, new() { [PerDay] = "5", ["Administration:Settings:UseStored"] = $"{useStored}" }, log,
                b => b.Configuration.AddEnvironmentVariables(prefix));
            Assert.That(app.Delivery().PerDay, Is.EqualTo(expected));
            Assert.That(app.Services.GetRequiredService<IOptions<DeliverySettings>>().Value.PerDay, Is.EqualTo(expected), "after the start");
            Assert.That(log.Text, Does.Contain(useStored
                ? "Information: Settings that administrators saved win over the file and the environment: DeliverySettings:PerDay"
                : "Warning: Settings that administrators saved do not count, because Administration:Settings:UseStored is false"));
        }
        finally
        {
            Environment.SetEnvironmentVariable($"{prefix}DeliverySettings__PerDay", null);
        }
    }

    [Test]
    public async Task The_switch_itself_cannot_be_saved()
    {
        await using var database = new AdministrationDatabase();
        await database.StoreAsync((PerDay, "8"), ("Administration:Settings:UseStored", "false"));
        await using var app = await AppConfigTestApp.StartAsync(database);
        Assert.That(app.Delivery().PerDay, Is.EqualTo(8));
        Assert.That(app.Services.GetRequiredService<AppConfigLoader>().Current.Unknown, Is.EqualTo(["Administration:Settings:UseStored"]));
    }

    [Test]
    public void No_setting_can_have_the_name_of_the_row_that_counts() => Assert.That(StoredSetting.Version, Does.Not.Contain(":"));
}
