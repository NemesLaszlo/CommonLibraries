using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Core;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>The files that Serilog writes for the page, and what the application says when there is something wrong with them.</summary>
public class LogFileStartTests
{
    private LogTestFolder _folder = null!;
    private AdministrationDatabase _database = null!;
    private TextSink _log = null!;

    [SetUp]
    public void Start()
    {
        _folder = new LogTestFolder();
        _database = new AdministrationDatabase();
        _log = new TextSink();
    }

    [TearDown]
    public async Task Stop()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task The_files_have_the_server_in_their_name_and_the_request_in_their_lines()
    {
        await using var app = await startAsync(server: "web 1", use: a => a.MapGet("/test/log", (HttpContext context, ILogger<LogFileStartTests> log) =>
        {
            log.LogInformation("In the request");
            return context.TraceIdentifier;
        }));
        using var response = await app.SendAsync(HttpMethod.Get, "test/log");
        Assert.That(_folder.Names, Is.EqualTo(new[] { $"TestShop-web_1-{DateTime.Now:yyyyMMdd}.log" }));
        Assert.That(_folder.Text, Does.Contain($"INF [{await response.Content.ReadAsStringAsync()}] In the request\n"));
        Assert.That(_log.Text, Does.Not.Contain("log files"));
    }

    [Test]
    public async Task A_command_does_not_write_into_the_file_of_the_application()
    {
        await using var app = await startAsync(server: "web-1");
        var command = CliHelper.Parse(["database", "help-me"], o => o.AddDatabaseCliOptions<DatabaseEngine>((_, _) => null!));
        Assert.That(command.Result, Is.EqualTo(CliParseResultType.CliError));
        await using (await startAsync(server: "web-1-again"))
            Assert.That(_folder.Names, Has.None.Contains("command"), "a mistyped command");

        command = CliHelper.Parse(["database", "migrations", "list"], o => o.AddDatabaseCliOptions<DatabaseEngine>((_, _) => null!));
        Assert.That(command.Result, Is.EqualTo(CliParseResultType.CliAction));
        await using var other = await startAsync(server: "web-1");
        var longName = new string('a', 64);
        await using var third = await startAsync(server: longName);
        Assert.That(_folder.Names.Select(n => n[..n.LastIndexOf('-')]), Is.EquivalentTo(new[]
        {
            "TestShop-web-1", "TestShop-web-1-again", "TestShop-web-1-command", $"TestShop-{longName[..56]}-command"
        }));
        Assert.That(app.Services.GetRequiredService<LogFileStore>().All().Select(f => f.Server), Does.Contain("web-1-command"));
    }

    [Test]
    public async Task Without_a_name_in_the_settings_it_is_that_of_the_computer()
    {
        await using var app = await _folder.StartAppAsync(_database);
        Assert.That(_folder.Names, Is.EqualTo(new[] { $"TestShop-{Environment.MachineName}-{DateTime.Now:yyyyMMdd}.log" }));
    }

    [Test]
    public async Task The_page_knows_the_files_that_Serilog_makes_and_Serilog_deletes_its_own_only()
    {
        // Of another server whose name starts in the same way.
        _folder.Add("TestShop-web-1-b-20200101.log", "");
        _folder.Add("TestShop-web-1-20200101.log", "old");
        await using var app = await startAsync(new() { ["Serilog:WriteTo:1:Args:fileSizeLimitBytes"] = "1024", ["Serilog:WriteTo:1:Args:retainedFileCountLimit"] = "3" });
        for (var i = 0; i < 100; i++)
            app.Logger.LogInformation("Line {Number} with some words", i);
        var files = app.Services.GetRequiredService<LogFileStore>().All();
        Assert.That(files.Select(f => f.Name), Is.EquivalentTo(_folder.Names));
        Assert.That(files.Select(f => f.Server), Is.EquivalentTo(new[] { "web-1", "web-1", "web-1", "web-1-b" }));
        Assert.That(files.Count(f => f.Name.StartsWith($"TestShop-web-1-{DateTime.Now:yyyyMMdd}_", StringComparison.Ordinal)), Is.EqualTo(3));
        Assert.That(_folder.Text, Does.Contain("Line 99 with"));
    }

    [Test]
    public async Task Old_files_go_after_their_time()
    {
        _folder.Add($"TestShop-web-1-{DateTime.Now.AddDays(-16):yyyyMMdd}.log", "");
        _folder.Add($"TestShop-web-1-{DateTime.Now.AddDays(-12):yyyyMMdd}.log", "");
        await using var app = await startAsync();
        Assert.That(_folder.Names, Is.EqualTo(new[]
        {
            $"TestShop-web-1-{DateTime.Now.AddDays(-12):yyyyMMdd}.log", $"TestShop-web-1-{DateTime.Now:yyyyMMdd}.log"
        }));
    }

    [Test]
    public async Task Without_an_entry_there_are_none_and_the_log_says_so()
    {
        await using var app = await startAsync(new() { ["Serilog:WriteTo:1:Name"] = "Console" });
        Assert.That(_folder.Names, Is.Empty);
        Assert.That(_log.Text, Does.Contain("INF [] The page for log files is empty, because Serilog:WriteTo has no entry File with a path"));
        Assert.That(await linesOfStatusAsync(app), Is.EqualTo(new[] { ("Enabled", "false", StatusState.None), ("Reason", "NotConfigured", StatusState.None) }));
    }

    [Test]
    public async Task With_a_folder_that_cannot_be_written_the_application_starts_and_says_why()
    {
        // A file is in its place, which no account may change into a folder.
        var blocked = Path.Combine(_folder.Add("file", ""), "logs");
        await using var app = await startAsync(new() { ["Serilog:WriteTo:1:Args:path"] = $"{blocked}/app.log" });
        Assert.That(app.Services.GetRequiredService<LogFileCheck>().Off, Is.EqualTo(LogFilesOff.CannotWrite));
        Assert.That(_log.Text, Does.Match(@"WRN \[\] There are no log files, because .+ cannot be written").And.Contain("\n  System.IO."));
        Assert.That(await linesOfStatusAsync(app), Is.SupersetOf(new[] { ("Enabled", "false", StatusState.Warning), ("Reason", "CannotWrite", StatusState.None) }));
    }

    [Test]
    public async Task Without_the_standard_logging_there_are_none_and_the_log_says_so()
    {
        var log = new TestLog();
        await using var app = await AdministrationTestApp.StartAsync(_database, LogTestFolder.EntryOf(_folder.Path), log: log);
        Assert.That(_folder.Names, Is.Empty);
        Assert.That(log.Text, Does.Contain("Warning: There are no log files, because the application does not log with"));
        Assert.That(await linesOfStatusAsync(app), Is.SupersetOf(new[] { ("Enabled", "false", StatusState.Warning), ("Reason", "NoStandardLogging", StatusState.None) }));
    }

    [Test]
    public async Task A_second_process_with_the_same_name_is_reported()
    {
        await using (var first = await startAsync())
        {
            Assert.That(_log.Text, Does.Not.Contain("Another process"));
            await using var second = await startAsync();
            Assert.That(_log.Text, Does.Match(@"WRN \[\] Another process with the name web-1 has its log files in .+ in Administration:ServerName\."));
            Assert.That(await linesOfStatusAsync(second), Is.SupersetOf(new[] { ("Enabled", "true", StatusState.Ok), ("OwnServerName", "false", StatusState.Warning) }));
            _log = new TextSink();
            await using var other = await startAsync(server: "web-2");
        }
        // After the first one has ended, as with a restart.
        await using var next = await startAsync();
        Assert.That(_log.Text, Does.Not.Contain("Another process"));
        Assert.That(Directory.GetFiles(_folder.Path, "*.lock").Select(Path.GetFileName), Is.EqualTo(new[] { "TestShop-web-1.lock" }));
    }

    [TestCase("formatter", "Serilog.Formatting.Json.JsonFormatter")]
    [TestCase("outputTemplate", "{{{Message}}}{NewLine}")]
    public async Task Of_files_in_another_format_the_log_says_that_they_cannot_be_searched(string argument, string value)
    {
        await using var app = await startAsync(new() { [$"Serilog:WriteTo:1:Args:{argument}"] = value });
        Assert.That(_folder.Text, Does.StartWith("{"));
        Assert.That(_log.Text, Does.Contain("WRN [] The page cannot search the log files").And.Contain("LogLineFormat, CommonLibraries.Administration\n"));
        Assert.That(await linesOfStatusAsync(app), Is.SupersetOf(new[] { ("Enabled", "true", StatusState.Ok), ("Searchable", "false", StatusState.Warning) }));
    }

    [Test]
    public async Task The_status_says_what_is_there_and_never_the_folder()
    {
        _folder.Add("TestShop-gone-20200101.log", "12345", DateTime.UtcNow);
        await using var app = await startAsync();
        // Jobs of the application may write in the meantime.
        var atLeast = _folder.Text.Length;
        var lines = await linesOfStatusAsync(app);
        Assert.That(lines.Select(l => l.Name), Is.EqualTo(["Enabled", "Files", "Bytes"]));
        Assert.That(lines, Is.SupersetOf(new[] { ("Enabled", "true", StatusState.Ok), ("Files", "2", StatusState.None) }));
        Assert.That(long.Parse(lines.Single(l => l.Name == "Bytes").Value), Is.InRange(atLeast, _folder.Text.Length));
        Assert.That(lines.Select(l => l.Value), Has.None.Contains(_folder.Path));
    }

    private Task<WebApplication> startAsync(Dictionary<string, string?>? settings = null, string server = "web-1", Action<WebApplication>? use = null)
    {
        var log = _log;
        return _folder.StartAppAsync(_database, settings, server, b => b.Services.AddSingleton<ILogEventSink>(log), use);
    }

    private static async Task<(string Name, string Value, StatusState State)[]> linesOfStatusAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return [.. (await scope.ServiceProvider.GetServices<IStatusSource>().OfType<LogFileStatus>().Single().GetAsync(default)).Select(l => (l.Name, l.Value, l.State))];
    }
}
