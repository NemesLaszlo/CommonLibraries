using CommonLibraries.Administration.Services;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>What the page reads from the entry <c>File</c> of <c>Serilog:WriteTo</c>.</summary>
public class LogFileTargetTests
{
    [TestCase("Shop-%SERVER_NAME%-.log", "Day", "Shop-web-2-20260501.log", "web-2")]
    [TestCase("Shop-%SERVER_NAME%-.log", "Day", "Shop-web-2-20260501_012.log", "web-2")]
    [TestCase("Shop-%SERVER_NAME%.log", "Day", "Shop-web-1220260501.log", "web-12")]
    [TestCase("%SERVER_NAME%-.log", "Month", "web-2-202605.log", "web-2")]
    [TestCase("%SERVER_NAME%-shop-.txt", "hour", "web-2-shop-2026050112_001.txt", "web-2")]
    [TestCase("Shop-%SERVER_NAME%.log", null, "Shop-web-2.log", "web-2")]
    [TestCase("Shop-.log", "Day", "Shop-20260501.log", "web-1")]
    [TestCase("Shop.log", "Infinite", "Shop.log", "web-1")]
    [TestCase("Shop-%SERVER_NAME%-.log", "Day", "Shop-20260501.log", null)]
    [TestCase("Shop-%SERVER_NAME%-.log", "Day", "Shop-web-2-202605.log", null)]
    [TestCase("Shop-%SERVER_NAME%-.log", "Day", "Shop-web-2-20260501.lock", null)]
    [TestCase("Shop-%SERVER_NAME%-.log", "Day", "Shop-web-2-20260501xlog", null)]
    [TestCase("Shop-%SERVER_NAME%-.log", "Day", "Shop-web 2-20260501.log", null)]
    [TestCase("Shop-%SERVER_NAME%-.log", "Day", "MyShop-web-2-20260501.log", null)]
    [TestCase("Shop-.log", "Day", "Shop-web-2-20260501.log", null)]
    public void The_name_of_a_file_tells_its_server(string path, string? interval, string file, string? expected) =>
        Assert.That(targetOf(("path", $"logs/{path}"), ("rollingInterval", interval)).ServerOf(file), Is.EqualTo(expected));

    [Test]
    public void The_folder_is_the_one_that_Serilog_takes()
    {
        Assert.That(targetOf(("path", "logs/app-.log")).Folder, Is.EqualTo(Path.Combine(Directory.GetCurrentDirectory(), "logs")));
        Assert.That(targetOf(("path", "app-.log")).Folder, Is.EqualTo(Directory.GetCurrentDirectory()));
        Assert.That(targetOf(("path", "logs/%SERVER_NAME%/app-.log")).Folder, Is.EqualTo(Path.Combine(Directory.GetCurrentDirectory(), "logs", "web-1")));
    }

    [Test]
    public void The_entry_is_found_by_its_name_at_every_place()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Serilog:WriteTo:0:Name"] = "Console",
            ["Serilog:WriteTo:0:Args:path"] = "wrong/app.log",
            ["Serilog:WriteTo:ForPeople:Name"] = "File",
            ["Serilog:WriteTo:ForPeople:Args:path"] = "right/app.log"
        };
        Assert.That(targetOf(settings).Folder, Does.EndWith("right"));
    }

    [TestCase(null)]
    [TestCase("")]
    public void Without_a_path_there_are_no_files(string? path)
    {
        var target = targetOf(("path", path));
        Assert.That(target.Folder, Is.Null);
        Assert.That(target.ServerOf("Shop-web-1-20260501.log"), Is.Null);
    }

    [Test]
    public void Without_an_entry_there_are_no_files() => Assert.That(targetOf(new Dictionary<string, string?>()).Folder, Is.Null);

    [TestCase("web-1", "web-1")]
    [TestCase("web.example.com", "web.example.com")]
    [TestCase("../../etc/web 1", ".._.._etc_web_1")]
    [TestCase("C:\\web:1*?", "C__web_1__")]
    public void The_name_of_a_server_stays_a_name(string server, string expected) => Assert.That(new LogServer(server).Name, Is.EqualTo(expected));

    private static LogFileTarget targetOf(params (string Name, string? Value)[] args) => targetOf(args
        .Select(a => KeyValuePair.Create($"Serilog:WriteTo:0:Args:{a.Name}", a.Value)).Append(new("Serilog:WriteTo:0:Name", "File")).ToDictionary());

    private static LogFileTarget targetOf(Dictionary<string, string?> settings) => new(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
        new ServerName(Options.Create(new ServerSettings { ServerName = "web-1" })));
}
