using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>When and where an application writes log files.</summary>
public class LogFileWriterTests
{
    private LogTestFolder _folder = null!;
    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start()
    {
        _folder = new LogTestFolder();
        _database = new AdministrationDatabase();
    }

    [TearDown]
    public async Task Stop()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task Files_are_there_without_any_setting()
    {
        await using var app = await _folder.StartAppAsync(_database);
        app.Logger.LogInformation("Order {Order} is paid", 7);
        Assert.That(_folder.Names, Has.Length.EqualTo(1));
        Assert.That(_folder.Names[0], Does.Match($@"^TestShop-.+-{DateTime.Now:yyyyMMdd}\.log$"));
        var lines = _folder.Text.Split('\n');
        Assert.That(lines[0], Does.EndWith("starts").And.Contain("The log of TestShop on "));
        Assert.That(lines, Has.Some.EndsWith("INF [] Order 7 is paid"));
    }

    [Test]
    public async Task Lines_of_a_request_have_its_id()
    {
        await using var app = await _folder.StartAppAsync(_database, use: a => a.MapGet("/test/log", (HttpContextId id, ILogger<LogFileWriterTests> log) =>
        {
            log.LogInformation("In the request");
            return id.Value;
        }), builder: b => b.Services.AddScoped<HttpContextId>());
        using var response = await app.SendAsync(HttpMethod.Get, "test/log");
        Assert.That(_folder.Text, Does.Contain($"INF [{await response.Content.ReadAsStringAsync()}] In the request\n"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Without_a_folder_of_the_application_there_are_none(bool withSetting)
    {
        await using var app = await _folder.StartAppAsync(_database, withSetting ? new() { ["Administration:LogFiles:Folder"] = _folder.Path } : null,
            withFolder: false);
        app.Logger.LogInformation("Hello");
        Assert.That(_folder.Names, Is.Empty);
        Assert.That(app.Services.GetRequiredService<LogFileWriter>().Off, Is.EqualTo(LogFilesOff.NoFolder));
    }

    [Test]
    public async Task The_setting_names_another_folder()
    {
        var other = Path.Combine(_folder.Path, "a", "b");
        await using var app = await _folder.StartAppAsync(_database, new() { ["Administration:LogFiles:Folder"] = other });
        Assert.That(_folder.Names, Is.Empty);
        Assert.That(Directory.GetFiles(other, "*.log"), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task Switched_off_there_are_none()
    {
        await using var app = await _folder.StartAppAsync(_database, new() { ["Administration:LogFiles:Enabled"] = "false" });
        app.Logger.LogInformation("Hello");
        Assert.That(_folder.Names, Is.Empty);
        Assert.That(app.Services.GetRequiredService<LogFileWriter>().Off, Is.EqualTo(LogFilesOff.SwitchedOff));
    }

    [Test]
    public async Task A_folder_below_the_application_is_found_from_every_working_directory()
    {
        await using var app = await _folder.StartAppAsync(_database, new() { ["Administration:LogFiles:Folder"] = "logs", ["Administration:LogFiles:Enabled"] = "false" });
        Assert.That(app.Services.GetRequiredService<LogFileWriter>().Folder, Is.EqualTo(Path.Combine(app.Environment.ContentRootPath, "logs")));
    }

    [Test]
    public async Task With_a_folder_that_cannot_be_written_the_application_starts_and_says_why()
    {
        // A file is in its place, which no account may change into a folder.
        var blocked = Path.Combine(_folder.Add("file", ""), "logs");
        var log = new TextSink();
        await using var app = await _folder.StartAppAsync(_database, new() { ["Administration:LogFiles:Folder"] = blocked },
            builder: b => b.Services.AddSingleton<ILogEventSink>(log));
        Assert.That(app.Services.GetRequiredService<LogFileWriter>().Off, Is.EqualTo(LogFilesOff.CannotWrite));
        Assert.That(log.Text, Does.Match(@"WRN \[\] Log files are off, because .+ cannot be written").And.Contain(Path.GetFileName(_folder.Path)).And.Contain("\n  System.IO."));
        await using var scope = app.Services.CreateAsyncScope();
        Assert.That(await linesOfStatusAsync(scope.ServiceProvider), Is.SupersetOf(new[] { ("Enabled", "false", StatusState.Warning), ("Reason", "CannotWrite", StatusState.None) }));
    }

    [Test]
    public async Task Without_the_standard_logging_there_are_none_and_the_log_says_so()
    {
        var log = new TestLog();
        await using var app = await AdministrationTestApp.StartAsync(_database, logFolder: _folder.Path, log: log);
        Assert.That(_folder.Names, Is.Empty);
        Assert.That(log.Text, Does.Contain("Warning: Log files are off, because the application does not log with"));
        await using var scope = app.Services.CreateAsyncScope();
        Assert.That(await linesOfStatusAsync(scope.ServiceProvider), Is.SupersetOf(new[] { ("Reason", "NoStandardLogging", StatusState.None) }));
    }

    [Test]
    public async Task The_status_says_what_is_there()
    {
        _folder.Add("TestShop-gone-20200101.log", "12345", DateTime.UtcNow);
        await using var app = await _folder.StartAppAsync(_database, server: "web-1");
        await using var scope = app.Services.CreateAsyncScope();
        // Jobs of the application may write in the meantime.
        var atLeast = _folder.Text.Length;
        var lines = await linesOfStatusAsync(scope.ServiceProvider);
        Assert.That(lines.Select(l => l.Name), Is.EqualTo(["Enabled", "KeepFor", "Files", "Bytes", "NotWrittenInLastHour"]));
        Assert.That(lines, Is.SupersetOf(new[]
        {
            ("Enabled", "true", StatusState.Ok), ("KeepFor", "1209600", StatusState.None), ("Files", "2", StatusState.None),
            ("NotWrittenInLastHour", "0", StatusState.Ok)
        }));
        Assert.That(long.Parse(lines.Single(l => l.Name == "Bytes").Value), Is.InRange(atLeast, _folder.Text.Length));
    }

    [Test]
    public async Task The_status_of_the_page_never_has_the_folder()
    {
        await using var app = await _folder.StartAppAsync(_database);
        await using var scope = app.Services.CreateAsyncScope();
        Assert.That((await linesOfStatusAsync(scope.ServiceProvider)).Select(l => l.Value), Has.None.Contains(_folder.Path));
    }

    [Test]
    public void A_disk_that_is_full_later_loses_lines_and_nothing_else()
    {
        var clock = new TestClock();
        using var writer = LogFileProcess.CreateWriter(Path.Combine(_folder.Path, "logs"), new LogFileSettings { MaxFileSize = "1kb" }, clock);
        using var log = new LoggerConfiguration().WriteTo.Sink(writer.Open()).CreateLogger();
        log.Information("Written");
        Assert.That(writer.LostInLastHour(), Is.Zero);
        // The next file cannot be made, because a folder has its name.
        var inTheWay = Directory.CreateDirectory(Path.Combine(_folder.Path, "logs", $"Shop-web-1-{DateTime.Now:yyyyMMdd}_001.log"));
        log.Information("Fills the first file {Text}", new string('x', 1024));
        for (var i = 0; i < 5; i++)
            log.Information("Lost");
        Assert.That(writer.LostInLastHour(), Is.EqualTo(5));
        // Not at once, because an attempt can take long.
        inTheWay.Delete();
        log.Information("Lost");
        clock.Ahead = TimeSpan.FromMinutes(1);
        log.Information("Written again");
        Assert.That(_folder.TextOf(Path.Combine("logs", inTheWay.Name)), Does.EndWith("Written again\n").And.Not.Contain("Lost"));
        clock.Ahead = TimeSpan.FromMinutes(62);
        Assert.That(writer.LostInLastHour(), Is.Zero);
    }

    [Test]
    public void Files_have_a_size_and_a_number_that_they_do_not_pass()
    {
        // Of another server, and so not counted.
        _folder.Add("Shop-web-1-b-20200101.log", "");
        _folder.Add("Shop-web-1-20200101.log", "old");
        using (var writer = LogFileProcess.CreateWriter(_folder.Path, new LogFileSettings { MaxFileSize = "1kb", MaxFiles = 3 }))
        using (var log = new LoggerConfiguration().WriteTo.Sink(writer.Open()).CreateLogger())
            for (var i = 0; i < 100; i++)
                log.Information("Line {Number} with some words", i);
        var today = $"Shop-web-1-{DateTime.Now:yyyyMMdd}_";
        Assert.That(_folder.Names, Has.Length.EqualTo(4).And.One.EqualTo("Shop-web-1-b-20200101.log"));
        Assert.That(_folder.Names.Count(n => n.StartsWith(today, StringComparison.Ordinal)), Is.EqualTo(3));
        Assert.That(new DirectoryInfo(_folder.Path).GetFiles().Select(f => f.Length), Is.All.LessThan(1024 + 200));
        Assert.That(_folder.Text, Does.Contain("Line 99 with"));
    }

    [TestCase("web-1", "web-1")]
    [TestCase("web.example.com", "web.example.com")]
    [TestCase("../../etc/web 1", ".._.._etc_web_1")]
    [TestCase("C:\\web:1*?", "C__web_1__")]
    public void The_name_of_a_server_stays_a_name(string server, string expected)
    {
        using (var writer = LogFileProcess.CreateWriter(_folder.Path, server: server))
            Assert.That(writer.Open(), Is.SameAs(writer));
        Assert.That(_folder.Names, Is.EqualTo(new[] { $"Shop-{expected}-{DateTime.Now:yyyyMMdd}.log" }));
    }

    [Test]
    public void The_next_day_has_a_file_of_its_own_and_the_old_ones_go()
    {
        var clock = new TestClock();
        var today = DateTime.Now.Date;
        string nameOf(int days, string number = "") => $"Shop-web-1-{today.AddDays(days):yyyyMMdd}{number}.log";
        foreach (var name in new[] { nameOf(-4), nameOf(-3), nameOf(-2), nameOf(0), nameOf(0, "_001"), $"Shop-web-2-{today.AddDays(-9):yyyyMMdd}.log" })
            _folder.Add(name, "old\n");
        using var writer = LogFileProcess.CreateWriter(_folder.Path, new LogFileSettings { KeepFor = TimeSpan.FromDays(3) }, clock);
        using var log = new LoggerConfiguration().WriteTo.Sink(writer.Open()).CreateLogger();
        log.Information("Of today");
        Assert.That(_folder.Names, Is.EquivalentTo(new[] { nameOf(-3), nameOf(-2), nameOf(0), nameOf(0, "_001"), $"Shop-web-2-{today.AddDays(-9):yyyyMMdd}.log" }));
        Assert.That(_folder.TextOf(nameOf(0)), Is.EqualTo("old\n"), "the last file of the day goes on");
        Assert.That(_folder.TextOf(nameOf(0, "_001")), Does.StartWith("old\n").And.Contain("Of today"));
        clock.Ahead = TimeSpan.FromDays(1);
        log.Information("Of tomorrow");
        Assert.That(_folder.TextOf(nameOf(1)), Does.EndWith("Of tomorrow\n").And.Not.Contain("Of today"));
        Assert.That(_folder.Names, Has.None.EqualTo(nameOf(-3)).And.One.EqualTo(nameOf(-2)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Two_processes_of_one_name_lose_no_line(bool ownSession)
    {
        if (ownSession && !OperatingSystem.IsLinux())
            Assert.Ignore("Only Linux has a command that starts a session.");
        const int lines = 3000;
        // As Linux starts a service.
        string[] session = ownSession ? ["setsid", "--wait"] : [];
        using var first = await LogFileProcess.StartAsync([.. session, .. commandOf("first", lines)]);
        using var second = await LogFileProcess.StartAsync([.. session, .. commandOf("second", lines)]);
        await LogFileProcess.LetWriteAsync(first, second);
        Assert.That(_folder.Names, Has.Length.GreaterThan(5), "files of 50 KB");
        LogFileProcess.CheckLines(_folder.Text, lines);
    }

    [Test]
    public async Task Without_locks_in_the_file_system_there_is_a_log_all_the_same()
    {
        if (OperatingSystem.IsWindows())
            Assert.Ignore("Every file system of Windows has locks.");
        // Then .NET takes no locks and says nothing, as on a file system without them.
        using var process = await LogFileProcess.StartAsync(commandOf("first", 1), LogFileProcess.ReadyWithoutTurns, ("DOTNET_SYSTEM_IO_DISABLEFILELOCKING", "1"));
        await LogFileProcess.LetWriteAsync(process);
        Assert.That(_folder.Text, Does.Contain("Line 0 of first"));
    }

    [Test]
    public async Task Without_turns_there_is_a_log_and_the_status_warns()
    {
        // As with a file of another account, it cannot be opened.
        Directory.CreateDirectory(Path.Combine(_folder.Path, "TestShop-web-1.lock"));
        var log = new TextSink();
        await using var app = await _folder.StartAppAsync(_database, server: "web-1", builder: b => b.Services.AddSingleton<ILogEventSink>(log));
        app.Logger.LogInformation("Written");
        Assert.That(_folder.Text, Does.Contain("Written"));
        Assert.That(log.Text, Does.Match(@"WRN \[\] In .+, processes cannot take turns.+Administration:ServerName would lose lines"));
        await using var scope = app.Services.CreateAsyncScope();
        Assert.That(await linesOfStatusAsync(scope.ServiceProvider), Is.SupersetOf(new[] { ("Enabled", "true", StatusState.Ok), ("TakesTurns", "false", StatusState.Warning) }));
    }

    [Test]
    public void A_process_that_hangs_costs_lines_and_not_the_application()
    {
        using var writer = LogFileProcess.CreateWriter(_folder.Path);
        using var log = new LoggerConfiguration().WriteTo.Sink(writer.Open()).CreateLogger();
        var watch = new System.Diagnostics.Stopwatch();
        using var other = lockOfAnother();
        using (other.TryTake(TimeSpan.Zero))
        {
            watch.Start();
            for (var i = 0; i < 20; i++)
                log.Information("Lost");
            watch.Stop();
        }
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
        Assert.That(writer.LostInLastHour(), Is.EqualTo(20));
        log.Information("Written again");
        Assert.That(_folder.Text, Does.Contain("Written again").And.Not.Contain("Lost"));
    }

    [Test]
    public void A_process_that_hangs_at_the_start_does_not_turn_the_files_off()
    {
        using var writer = LogFileProcess.CreateWriter(_folder.Path);
        using var log = new LoggerConfiguration().WriteTo.Sink(writer).CreateLogger();
        using var other = lockOfAnother();
        using (other.TryTake(TimeSpan.Zero))
            writer.Open();
        Assert.That(writer.Off, Is.Null);
        Assert.That(writer.HasNoTurns, Is.False);
        Assert.That(writer.LostInLastHour(), Is.EqualTo(1));
        log.Information("Written");
        Assert.That(_folder.Text, Does.Contain("Written"));
    }

    [Test]
    public async Task An_entry_whose_text_takes_long_stops_only_the_thread_that_logs_it()
    {
        using var writer = LogFileProcess.CreateWriter(_folder.Path);
        using var log = new LoggerConfiguration().WriteTo.Sink(writer.Open()).CreateLogger();
        using var blocked = new ManualResetEventSlim();
        using var end = new ManualResetEventSlim();
        var hangs = Task.Run(() => log.Error(new HangingException(() =>
        {
            blocked.Set();
            end.Wait();
        }), "Hangs"));
        try
        {
            Assert.That(blocked.Wait(TimeSpan.FromSeconds(30)), Is.True);
            Assert.That(Task.Run(() => log.Information("In the meantime")).Wait(TimeSpan.FromSeconds(30)), Is.True);
            Assert.That(_folder.Text, Does.Contain("In the meantime").And.Not.Contain("Hangs"));
        }
        finally
        {
            end.Set();
            await hangs;
        }
        Assert.That(_folder.Text, Does.Contain("Hangs\n  Went on"));
    }

    private string[] commandOf(string name, int lines) => LogFileProcess.CommandOf(typeof(LogFileProcess).Assembly.Location, _folder.Path, name, lines);

    private LogFileLock lockOfAnother() => new(Path.Combine(_folder.Path, "Shop-web-1.lock"));

    private static async Task<(string Name, string Value, StatusState State)[]> linesOfStatusAsync(IServiceProvider services) =>
        [.. (await services.GetServices<IStatusSource>().OfType<LogFileStatus>().Single().GetAsync(default)).Select(l => (l.Name, l.Value, l.State))];

    private sealed class HangingException(Action hang) : Exception
    {
        public override string ToString()
        {
            hang();
            return "Went on";
        }
    }

    private sealed class HttpContextId(Microsoft.AspNetCore.Http.IHttpContextAccessor http)
    {
        public string Value => http.HttpContext!.TraceIdentifier;
    }
}
