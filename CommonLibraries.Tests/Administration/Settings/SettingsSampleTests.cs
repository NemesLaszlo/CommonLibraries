using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.Settings;

/// <summary>Applications copy from CommonLibraries.Administration/appsettings.sample.json, so it has to say what the code does.</summary>
public class SettingsSampleTests
{
    private static readonly SettingsSample sample = SettingsSample.Of("CommonLibraries.Administration");

    // Every settings class of the section, as a new one has it and as the application reads it.
    private static readonly (string Section, object Defaults, Func<IServiceProvider, object> Read)[] classes =
    [
        entry<ServerSettings>(ServerSettings.Section),
        entry<ApplicationSettings>(ApplicationSettings.Section),
        entry<AuditSettings>(AuditSettings.Section),
        entry<ApiErrorSettings>(ApiErrorSettings.Section),
        entry<AppConfigSettings>(AppConfigSettings.Section),
        entry<CleanUpSettings>(CleanUpSettings.Section),
        entry<ConfigSyncSettings>(ConfigSyncSettings.Section)
    ];

    private static readonly Setting[] settings = [.. classes.SelectMany(c => settingsOf(c.Defaults, c.Section))];

    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AdministrationDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public void The_file_has_every_setting_with_its_default_and_an_explanation() => sample.CheckAgainst(settings, ServerSettings.Section, ConfigSyncSettings.Section);

    [Test]
    public async Task An_application_starts_with_the_whole_file()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, valuesOf(sample.Configuration));
        Assert.That(app.Services.GetRequiredService<LogFileTarget>().Folder, Is.Null);
    }

    [Test]
    public async Task Every_setting_of_the_file_is_read()
    {
        // Values that also pass the checks.
        var changed = settings.Select(s => s.Key switch
        {
            _ when s.Key.EndsWith("Url", StringComparison.Ordinal) => KeyValuePair.Create(s.Key, (object)"https://example.com/changed"),
            _ => KeyValuePair.Create(s.Key, s.Changed)
        }).ToDictionary();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(changed.SelectMany(s => s.Value is Array list
            ? list.Cast<object>().Select((item, i) => KeyValuePair.Create($"{s.Key}:{i}", (string?)$"{item}"))
            : [KeyValuePair.Create(s.Key, (string?)$"{s.Value}")])).Build();
        await using var app = await AdministrationTestApp.StartAsync(_database, valuesOf(configuration));
        Assert.Multiple(() =>
        {
            foreach (var read in classes.SelectMany(c => settingsOf(c.Read(app.Services), c.Section)))
                Assert.That(read.Value, Is.EqualTo(changed[read.Key]), read.Key);
        });
    }

    [Test]
    public async Task The_files_say_which_settings_the_page_changes()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var fields = app.Services.GetRequiredService<SettingFields>().Groups.SelectMany(g => g.Fields).Select(f => f.Name);
        SettingsSample[] samples = [sample, SettingsSample.Of("CommonLibraries.Accounts")];
        Assert.That(samples.SelectMany(s => s.Keys.Where(key => s.CommentsOf(key).Any(line => line.Contains("administrators can change this on the app " +
            "configuration page")))), Is.EquivalentTo(fields));
    }

    [Test]
    public void The_sample_of_the_log_names_the_format_that_the_page_searches() =>
        Assert.That(SettingsSample.Of("CommonLibraries.AspNetCore").CommentsOf("Serilog:WriteTo"),
            Has.One.Contains($"{typeof(LogLineFormat).FullName}, {typeof(LogLineFormat).Assembly.GetName().Name}"));

    [Test]
    public void The_file_is_not_copied_with_the_library() =>
        Assert.That(Directory.GetFiles(AppContext.BaseDirectory, "*.sample.json", SearchOption.AllDirectories), Is.Empty);

    private static (string, object, Func<IServiceProvider, object>) entry<TSettings>(string section) where TSettings : class, new() =>
        (section, new TSettings(), services => services.GetRequiredService<IOptionsMonitor<TSettings>>().CurrentValue);

    // Every job has a time for its first run and filters for days. A sync that waits for a certain day would make no sense, so the file does
    // not offer them.
    private static IEnumerable<Setting> settingsOf(object values, string section) => Setting.AllOf(values, section)
        .Where(s => section != ConfigSyncSettings.Section || s.Key is "ConfigSync:Enabled" or "ConfigSync:IntervalSettings:Interval");

    private static Dictionary<string, string?> valuesOf(IConfiguration configuration) =>
        configuration.AsEnumerable().Where(s => s.Value != null).ToDictionary(s => s.Key, s => s.Value);
}
