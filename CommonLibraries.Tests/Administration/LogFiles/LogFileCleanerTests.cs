using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>What servers that are gone have left in the folder of the log files.</summary>
public class LogFileCleanerTests
{
    private LogTestFolder _folder = null!;
    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => (_folder, _database) = (new LogTestFolder(), new AdministrationDatabase());

    [TearDown]
    public async Task Stop()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task Old_files_of_other_servers_go()
    {
        add("TestShop-gone-20260501.log", days: 200);
        add("TestShop-gone-20260501_001.log", days: 15);
        add("TestShop-gone-20260516.log", days: 13);
        add("OtherShop-gone-20260501.log", days: 200);
        add("notes.txt", days: 200);
        // A server that has not written for long, and still has its file open.
        add($"TestShop-quiet-{DateTime.Now:yyyyMMdd}.log", days: 200);
        await using var app = await _folder.StartAppAsync(_database, server: "web-1");
        // Serilog looks after those of this server, when it begins a new file.
        add("TestShop-web-1-20260501.log", days: 200);
        Assert.That(clean(app), Is.EqualTo(2));
        Assert.That(_folder.Names, Is.EquivalentTo(new[]
        {
            "TestShop-gone-20260516.log", "TestShop-web-1-20260501.log", "OtherShop-gone-20260501.log", "notes.txt",
            $"TestShop-quiet-{DateTime.Now:yyyyMMdd}.log", $"TestShop-web-1-{DateTime.Now:yyyyMMdd}.log"
        }));
    }

    [TestCase("retainedFileTimeLimit", null, 200, TestName = "Nothing goes without a time limit")]
    [TestCase("retainedFileTimeLimit", "00:30:00", 1, TestName = "Nothing of the last two days goes")]
    public async Task Files_stay(string name, string? value, int days)
    {
        add("TestShop-gone-20260501.log", days);
        await using var app = await _folder.StartAppAsync(_database, new() { [$"Serilog:WriteTo:1:Args:{name}"] = value }, server: "web-1");
        Assert.That(clean(app), Is.Zero);
        Assert.That(_folder.Names, Does.Contain("TestShop-gone-20260501.log"));
    }

    [Test]
    public async Task A_file_without_a_day_is_never_too_old()
    {
        add("TestShop-gone-.log", days: 200);
        await using var app = await _folder.StartAppAsync(_database, new() { ["Serilog:WriteTo:1:Args:rollingInterval"] = "Infinite" }, server: "web-1");
        Assert.That(app.Services.GetRequiredService<LogFileStore>().All().Select(f => f.Server), Does.Contain("gone"));
        Assert.That(clean(app), Is.Zero, "its server may still have it open");
    }

    [Test]
    public async Task The_lock_of_a_server_that_crashed_goes_after_its_last_file()
    {
        add("TestShop-gone.lock", days: 3);
        add("TestShop-with-files.lock", days: 3);
        add("TestShop-with-files-20260516.log", days: 13);
        add("TestShop-new.lock", days: 1);
        add("OtherShop-gone.lock", days: 3);
        var running = add("TestShop-running.lock", days: 3);
        await using var app = await _folder.StartAppAsync(_database, server: "web-1");
        using (new FileStream(running, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            clean(app);
        Assert.That(Directory.GetFiles(_folder.Path, "*.lock").Select(Path.GetFileName), Is.EquivalentTo(new[]
        {
            "TestShop-with-files.lock", "TestShop-new.lock", "OtherShop-gone.lock", "TestShop-running.lock", "TestShop-web-1.lock"
        }));
    }

    [Test]
    public async Task Without_a_server_in_the_names_all_files_are_its_own()
    {
        await using var app = await _folder.StartAppAsync(_database, new() { ["Serilog:WriteTo:1:Args:path"] = $"{_folder.Path}/TestShop-.log" }, server: "web-1");
        add("TestShop-20260501.log", days: 200);
        add("TestShop-gone.lock", days: 3);
        Assert.That(clean(app), Is.Zero);
        Assert.That(app.Services.GetRequiredService<LogFileTarget>().ServerOfLock("TestShop.lock"), Is.EqualTo("web-1"));
        Assert.That(_folder.Names, Does.Contain("TestShop-20260501.log"));
        Assert.That(File.Exists(Path.Combine(_folder.Path, "TestShop-gone.lock")), "not of this form");
    }

    [Test]
    public async Task An_application_that_writes_no_files_deletes_none()
    {
        add("TestShop-gone-20260501.log", days: 200);
        await using var app = await _folder.StartAppAsync(_database, writes: false);
        Assert.That(clean(app), Is.Zero);
        Assert.That(_folder.Names, Is.Not.Empty);
    }

    private string add(string name, int days) => _folder.Add(name, "", DateTime.UtcNow.AddDays(-days));

    private static int clean(WebApplication app) => app.Services.GetRequiredService<LogFileCleaner>().Run();
}
