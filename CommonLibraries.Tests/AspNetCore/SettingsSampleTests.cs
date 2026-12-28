using System.Text.Json;
using System.Text.RegularExpressions;
using CommonLibraries.AspNetCore.Cors.Settings;
using CommonLibraries.AspNetCore.HostedJobs;
using CommonLibraries.AspNetCore.SecurityHeaders;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using CommonLibraries.AspNetCore.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Events;

namespace CommonLibraries.Tests.AspNetCore;

/// <summary>Applications copy from CommonLibraries.AspNetCore/appsettings.sample.json, so it has to say what the code does.</summary>
public class SettingsSampleTests
{
    private const string JobSection = "Jobs:Example";

    private static readonly SettingsSample sample = SettingsSample.Of("CommonLibraries.AspNetCore");

    private sealed class ExampleJobSettings : HostedJobSettings;

    private static List<Setting> settings(HostSettings host, CorsHeaders cors, SecurityHeadersSettings headers, HostedJobSettings job) =>
    [
        .. Setting.AllOf(host, HostSettings.Section),
        .. Setting.AllOf(cors, "HttpSettings:Cors"),
        .. Setting.AllOf(headers, "SecurityHeaders"),
        .. Setting.AllOf(job, JobSection)
    ];

    // The time between two runs has no value in the settings class: the schedule fills it in.
    private static List<Setting> defaults() => settings(new HostSettings(), new CorsHeaders(), new SecurityHeadersSettings(),
        new ExampleJobSettings { IntervalSettings = { Interval = HostedJobSchedule.DefaultInterval } });

    [Test]
    public void The_file_has_every_setting_with_its_default_and_an_explanation() =>
        sample.CheckAgainst(defaults(), "HttpSettings", "SecurityHeaders", "Jobs");

    [Test]
    public void Every_setting_of_the_file_is_read()
    {
        var configuration = SettingsSample.Changed(defaults());
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddConfiguration(configuration);
        builder.Common().ConfigureListenUrls();
        builder.Services.Common().AddCors(cors => cors.SetDefault(configuration));
        builder.Services.Common().AddSecurityHeaders(configuration);
        builder.Services.Configure<ExampleJobSettings>(configuration.GetSection(JobSection));
        using var services = builder.Services.BuildServiceProvider();

        var read = settings(new HostSettings { Urls = builder.WebHost.GetSetting(WebHostDefaults.ServerUrlsKey)?.Split(';') }, of<CorsHeaders>(),
            of<SecurityHeadersSettings>(), of<ExampleJobSettings>());
        Assert.Multiple(() =>
        {
            foreach (var (setting, changed) in read.Zip(defaults()))
                Assert.That(setting.Value, Is.EqualTo(changed.Changed), setting.Key);
        });

        T of<T>() where T : class => services.GetRequiredService<IOptions<T>>().Value;
    }

    [Test]
    public void The_log_settings_are_those_of_the_code()
    {
        var levels = Enum.GetValues<LogChannel>().Select(SerilogMinimumLevelReader.ChannelKey).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(sample.Keys.Where(key => key.StartsWith("Serilog:", StringComparison.Ordinal)),
                Is.EquivalentTo([.. levels, "Serilog:Using", "Serilog:WriteTo"]));
            foreach (var level in levels)
                Assert.That(sample.Configuration[level], Is.EqualTo($"{SerilogMinimumLevelReader.FallbackLevel}"), level);
            sample.CheckChoices(levels[0], Enum.GetNames<LogEventLevel>(), $"{SerilogMinimumLevelReader.FallbackLevel}");
            // Without targets, the application logs to the console in this form.
            Assert.That(sample.Configuration.GetSection("Serilog:WriteTo").GetChildren().Select(target => target["Name"]), Is.EqualTo(["Console"]));
            Assert.That(sample.Configuration["Serilog:WriteTo:0:Args:outputTemplate"], Is.EqualTo(CommonAppBuilder.LogTemplate));
        });
    }

    [Test]
    public async Task The_entry_for_files_can_be_copied()
    {
        var folder = Directory.CreateTempSubdirectory("commonlibraries-log-");
        try
        {
            var comments = sample.CommentsOf("Serilog:WriteTo");
            var entry = string.Join('\n', comments.SkipWhile(line => line != "  {").TakeWhile(line => line != "  }")) + "}";
            Assert.That(JsonDocument.Parse(entry).RootElement.GetProperty("Args").EnumerateObject().Select(arg => arg.Name),
                Is.SubsetOf(comments.Select(line => line.Split(':')[0])), "each is explained");

            await logAsync($$"""{ "Serilog": { "WriteTo": [ {{entry.Replace("logs/", $"{folder.FullName.Replace('\\', '/')}/")}} ] } }""");

            var file = folder.GetFiles().Single();
            Assert.That(file.Name, Does.Match($"^Shop-{Regex.Escape(LogServer.Clean(Environment.MachineName))}-[0-9]{{8}}[.]log$"));
            Assert.That(await File.ReadAllTextAsync(file.FullName), Does.Contain("[INF ").And.Contain("] A line of the application"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test]
    public void Every_rolling_interval_is_named()
    {
        var comments = sample.CommentsOf("Serilog:WriteTo").SkipWhile(line => !line.StartsWith("rollingInterval:", StringComparison.Ordinal));
        Assert.That(string.Join(' ', comments.Take(3)).Split(' ', ',', ':'), Is.SupersetOf(Enum.GetNames<RollingInterval>()));
    }

    [TestCase("""{ }""")]
    [TestCase("""{ "Serilog": { "Using": [], "WriteTo": [] } }""")]
    public async Task Without_a_target_the_console_gets_the_log(string settings)
    {
        var console = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);
        try
        {
            await logAsync(settings);
        }
        finally
        {
            Console.SetOut(console);
        }
        Assert.That(output.ToString(), Does.Contain("A line of the application"));
    }

    [Test]
    public void The_file_is_not_copied_into_an_application() =>
        Assert.That(Directory.GetFiles(AppContext.BaseDirectory, "*.sample.json", SearchOption.AllDirectories), Is.Empty);

    private static async Task logAsync(string settings)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(settings)));
        builder.Common().ConfigureStandardLogging();
        await using var app = builder.Build();
        app.Logger.LogInformation("A line of the application");
    }
}
