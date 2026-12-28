using System.Diagnostics;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Tests.Live;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>
/// Log files in containers as they should be run: with a read-only disk, without root, and with nothing to write into but a volume.
/// </summary>
[Category("Live")]
public class LogFileContainerTests
{
    private const string Image = "mcr.microsoft.com/dotnet/aspnet:10.0-alpine";
    private readonly string _name = $"commonlibraries-test-logs-{Guid.NewGuid():N}";

    [OneTimeSetUp]
    public static void NeedServers() => LiveTests.NeedServers();

    [SetUp]
    public async Task MakeVolume()
    {
        await dockerAsync("volume", "create", _name);
        await dockerAsync("run", "--rm", "--user", "0", "-v", $"{_name}:/data", Image, "chmod", "777", "/data");
    }

    [TearDown]
    public Task RemoveVolume() => dockerAsync("volume", "rm", "--force", _name);

    [Test]
    public async Task Two_containers_with_a_read_only_disk_have_files_of_their_own_and_a_third_with_a_taken_name_is_reported()
    {
        const int lines = 3000;
        using var first = await LogFileProcess.StartAsync(commandOf("first", "web-1", lines));
        using var second = await LogFileProcess.StartAsync(commandOf("second", "web-2", lines));
        using var third = await LogFileProcess.StartAsync(commandOf("third", "web-1", 0), LogFileProcess.NameTaken);
        await LogFileProcess.LetWriteAsync(third);
        await LogFileProcess.LetWriteAsync(first, second);
        foreach (var server in new[] { "web-1", "web-2" })
        {
            var text = await dockerAsync("run", "--rm", "-v", $"{_name}:/data", Image, "sh", "-c", $"cat /data/logs/TestShop-{server}-*.log");
            Assert.That(text.Split('\n').SkipLast(1).Select(l => LogLineFormat.TryRead(l, out _)), Is.All.True, "no line is torn");
            Assert.That(text.Split('\n').Where(l => l.Contains("] Line ")).Select(l => l[(l.IndexOf(']') + 2)..]),
                Is.EqualTo(Enumerable.Range(0, lines).Select(i => $"Line {i} of {server}")));
        }
    }

    // Like every program for .NET, that of the tests runs on each system.
    private string[] commandOf(string name, string server, int lines) =>
    [
        "docker", "run", "--rm", "--interactive", "--name", $"{_name}-{name}", "--read-only", "--user", "1654",
        "-v", $"{_name}:/data", "-v", $"{AppContext.BaseDirectory}:/app:ro", Image,
        .. LogFileProcess.CommandOf("/app/CommonLibraries.Tests.dll", "/data/logs", server, lines)
    ];

    private static async Task<string> dockerAsync(params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true })!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, $"docker {string.Join(' ', arguments)}");
        return output;
    }
}
