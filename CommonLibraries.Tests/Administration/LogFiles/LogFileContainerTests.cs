using System.Diagnostics;
using CommonLibraries.Tests.Live;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>
/// Log files in containers as they should be run: with a read-only disk, without root, and with nothing to write into but a volume and a
/// folder for temporary files that is not <c>/tmp</c>.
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
    public async Task Two_containers_with_a_read_only_disk_write_one_file_and_lose_no_line()
    {
        const int lines = 3000;
        using var first = await LogFileProcess.StartAsync(commandOf("first", lines));
        using var second = await LogFileProcess.StartAsync(commandOf("second", lines));
        await LogFileProcess.LetWriteAsync(first, second);
        LogFileProcess.CheckLines(await dockerAsync("run", "--rm", "-v", $"{_name}:/data", Image, "sh", "-c", "cat /data/logs/*.log"), lines);
    }

    // Like every program for .NET, that of the tests runs on each system.
    private string[] commandOf(string name, int lines) =>
    [
        "docker", "run", "--rm", "--interactive", "--name", $"{_name}-{name}", "--read-only", "--user", "1654",
        "--tmpfs", "/tmp/shop:uid=1654", "--env", "TMPDIR=/tmp/shop", "-v", $"{_name}:/data", "-v", $"{AppContext.BaseDirectory}:/app:ro", Image,
        .. LogFileProcess.CommandOf("/app/CommonLibraries.Tests.dll", "/data/logs", name, lines)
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
