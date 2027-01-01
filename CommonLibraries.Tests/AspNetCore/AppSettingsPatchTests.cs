using CommonLibraries.AspNetCore.Services.AppSettingsPatch;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.AspNetCore;

public class AppSettingsPatchTests
{
    private const string Template = """
        // Settings of the application
        {
          // Where it listens
          "HttpSettings": {
            "Urls": [ "http://localhost:5000" ],
            /* Several
               lines */
            "Timeout": 30, // seconds
            "Ratio": 1.10
          },
          "Name": "default",
          "Hosts": [ "sample.example" ],
          "Mail": { "Server": null, "Port": 25 }
          // the end
        }
        """;

    private string _folder = null!;

    private string SettingsPath => Path.Combine(_folder, "appsettings.json");

    [SetUp]
    public void CreateFolder() => _folder = Directory.CreateTempSubdirectory("commonlibraries-").FullName;

    [TearDown]
    public void DeleteFolder() => Directory.Delete(_folder, true);

    [Test]
    public void New_settings_are_added_and_old_values_stay()
    {
        var (saved, content) = patch("""
            {
              "name": "mine",
              "HttpSettings": { "Urls": [ /* inside */ "http://*:80", "http://*:81" ], "Timeout": 1e2 },
              "Hosts": [],
              "Mine": { "Since": "2026-01-02T03:04:05Z" }
            }
            """);
        Assert.That(saved, Is.True);
        Assert.That(content, Is.EqualTo("""
            // Settings of the application
            {
              // Where it listens
              "HttpSettings": {
                "Urls": [
                  // inside
                  "http://*:80",
                  "http://*:81"
                ],
                /* Several
                   lines */
                "Timeout": 1e2, // seconds
                "Ratio": 1.10
              },
              "Name": "mine",
              "Hosts": [],
              "Mail": {
                "Server": null,
                "Port": 25
              },
              "Mine": {
                "Since": "2026-01-02T03:04:05Z"
              }
              // the end
            }
            """.ReplaceLineEndings("\n")));
        Assert.That(File.ReadAllText(SettingsPath), Is.EqualTo(content));
        Assert.That(Directory.GetFiles(_folder, "*.backup.*"), Has.Length.EqualTo(1));
    }

    [Test]
    public void A_comment_stays_on_the_line_of_its_setting()
    {
        const string settings = """
            {
              "A": 1, // about A
              // about B
              "B": { // about C
                "C": 2
              }, // the end of B
              "D": 3 // about D
            }
            """;
        var document = JsonDocumentWithComments.Parse(settings);
        var written = document.WithValuesOf(JsonDocumentWithComments.Parse("""{ "A": 5 }"""), keepUnknown: true).Write("\n");
        Assert.That(written, Is.EqualTo("""
            {
              "A": 5, // about A
              // about B
              "B": {
                // about C
                "C": 2
              }, // the end of B
              "D": 3 // about D
            }
            """.ReplaceLineEndings("\n")));
        Assert.That(JsonDocumentWithComments.Parse(written).Write("\n"), Is.EqualTo(written));
    }

    [Test]
    public void A_second_run_changes_nothing()
    {
        var (_, first) = patch("""{ "Name": "mine" }""" + "\r\n");
        var (saved, second) = patch(null);
        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.True);
            Assert.That(second, Is.EqualTo(first));
            Assert.That(first, Does.Contain("\r\n  \"Name\": \"mine\",\r\n").And.EndWith("}\r\n"), "keeps the line ends of the file");
            Assert.That(Directory.GetFiles(_folder, "*.backup.*"), Has.Length.EqualTo(1));
        });
    }

    [Test]
    public void A_setting_that_changed_its_kind_gets_the_new_default() =>
        Assert.That(patch("""{ "Mail": "smtp.example" }""").Content, Does.Contain("\"Port\": 25").And.Not.Contain("smtp.example"));

    [Test]
    public void Unknown_settings_can_be_removed() =>
        Assert.That(patch("""{ "Old": 1 }""", removeUnknown: true).Content, Does.Not.Contain("Old"));

    [TestCase("{ not json")]
    [TestCase("[]")]
    [TestCase("""{ "Mail:Port": 5 }""", Description = "the setting would be there twice")]
    public void A_file_that_cannot_be_updated_is_left_alone(string settings)
    {
        var (saved, content) = patch(settings);
        Assert.That((saved, content), Is.EqualTo((false, (string?)null)));
        Assert.That(File.ReadAllText(SettingsPath), Is.EqualTo(settings));
        Assert.That(Directory.GetFiles(_folder), Has.Length.EqualTo(2));
    }

    [Test]
    public async Task Without_a_template_the_application_starts_with_the_settings_it_has()
    {
        const string settings = """{ "Name": "mine" }""";
        File.WriteAllText(SettingsPath, settings);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _folder });
        builder.Common().ConfigureAppSettingsPatch();
        await using var app = builder.Build();
        using var log = new TestLog();
        app.Services.GetRequiredService<IAppSettingsPatchService>().LogEntries(log);
        Assert.That(log.Text.TrimEnd(), Is.EqualTo("Information: appsettings.json was not updated, because there is no appsettings.template.json"));
        Assert.That((app.Configuration["Name"], File.ReadAllText(SettingsPath)), Is.EqualTo(("mine", settings)));
        Assert.That(Directory.GetFiles(_folder), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task The_application_starts_with_the_updated_settings()
    {
        File.WriteAllText(Path.Combine(_folder, "appsettings.template.json"), Template);
        File.WriteAllText(SettingsPath, """{ "Name": "mine" }""");
        await expectSettings();
    }

    [Test]
    public async Task A_read_only_file_still_gives_the_new_defaults()
    {
        File.WriteAllText(Path.Combine(_folder, "appsettings.template.json"), Template);
        File.WriteAllText(SettingsPath, """{ "Name": "mine" }""");
        File.SetAttributes(SettingsPath, FileAttributes.ReadOnly);
        try
        {
            if (canWrite())
                Assert.Ignore("This user may write to read-only files.");
            await expectSettings();
            Assert.That(File.ReadAllText(SettingsPath), Is.EqualTo("""{ "Name": "mine" }"""));
        }
        finally
        {
            foreach (var file in Directory.GetFiles(_folder))
                File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    // ASP.NET Core skips hidden and system files, so the settings have to come from memory.
    [TestCase(FileAttributes.Hidden, Template)]
    [TestCase(FileAttributes.System, Template)]
    [TestCase(FileAttributes.Hidden, null)]
    [TestCase(FileAttributes.Hidden, """{ "Mail": { "Port": 1 }, "Mail:Port": 2 }""", Description = "the setting would be there twice")]
    public async Task A_hidden_file_still_gives_its_settings(FileAttributes attribute, string? template)
    {
        const string settings = """{ "Name": "mine", "Mail": { "Port": 25 } }""";
        File.WriteAllText(SettingsPath, settings);
        if (template != null)
            File.WriteAllText(Path.Combine(_folder, "appsettings.template.json"), template);
        File.SetAttributes(SettingsPath, attribute);
        try
        {
            await expectSettings();
            Assert.That(File.ReadAllText(SettingsPath), Is.EqualTo(settings));
        }
        finally
        {
            File.SetAttributes(SettingsPath, FileAttributes.Normal);
        }
    }

    [Test]
    public async Task A_hidden_file_that_is_up_to_date_still_gives_its_settings()
    {
        patch("""{ "Name": "mine" }""");
        File.SetAttributes(SettingsPath, FileAttributes.Hidden);
        try
        {
            await expectSettings();
        }
        finally
        {
            File.SetAttributes(SettingsPath, FileAttributes.Normal);
        }
    }

    [Test]
    [Platform("Win")]
    public void A_hidden_file_that_is_not_valid_does_not_stop_the_start()
    {
        File.WriteAllText(SettingsPath, "{ not json");
        File.SetAttributes(SettingsPath, FileAttributes.Hidden);
        try
        {
            Assert.That(patch(null), Is.EqualTo((false, (string?)null)));
        }
        finally
        {
            File.SetAttributes(SettingsPath, FileAttributes.Normal);
        }
    }

    private bool canWrite()
    {
        try
        {
            using var _ = File.OpenWrite(SettingsPath);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task expectSettings()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _folder });
        builder.Common().ConfigureAppSettingsPatch();
        // A later change of the sources loads all of them again.
        builder.Configuration.Sources.Insert(0, new Microsoft.Extensions.Configuration.Memory.MemoryConfigurationSource());
        await using var app = builder.Build();
        Assert.That((app.Configuration["Name"], app.Configuration["Mail:Port"]), Is.EqualTo(("mine", "25")));
        using var log = new TestLog();
        app.Services.GetRequiredService<IAppSettingsPatchService>().LogEntries(log);
        Assert.That(log.Text, Does.Contain("appsettings.json"));
    }

    private (bool Saved, string? Content) patch(string? settings, bool removeUnknown = false)
    {
        File.WriteAllText(Path.Combine(_folder, "appsettings.template.json"), Template.ReplaceLineEndings("\n"));
        if (settings != null)
            File.WriteAllText(SettingsPath, settings.EndsWith("\r\n", StringComparison.Ordinal) ? settings : settings.ReplaceLineEndings("\n"));
        return new AppSettingsPatchService().Patch(_folder, new PatchAppSettingsConfig { RemoveUnknownSettings = removeUnknown });
    }
}
