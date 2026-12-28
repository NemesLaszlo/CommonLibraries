using System.Diagnostics;
using System.Text.RegularExpressions;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Services;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>A process that writes log files.</summary>
internal static partial class LogFileProcess
{
    public const string Ready = "ready";
    public const string ReadyWithoutTurns = "ready, but without turns";

    /// <summary>The command of a process that opens its log file, and waits for a line of input before it writes.</summary>
    /// <param name="program">The assembly of the tests.</param>
    /// <param name="folder">The folder of the files.</param>
    /// <param name="name">What each line says.</param>
    /// <param name="lines">How many lines.</param>
    public static string[] CommandOf(string program, string folder, string name, int lines) =>
        ["dotnet", "exec", program, folder, name, $"{lines}"];

    /// <summary>Starts a process, and waits until it says that it is ready.</summary>
    public static async Task<Process> StartAsync(string[] command, string expected = Ready, params (string Name, string Value)[] environment)
    {
        var start = new ProcessStartInfo(command[0], command[1..])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };
        foreach (var (name, value) in environment)
            start.Environment[name] = value;
        var process = Process.Start(start)!;
        Assert.That(await process.StandardOutput.ReadLineAsync(), Is.EqualTo(expected));
        return process;
    }

    /// <summary>Lets these processes write at the same time, and waits until they have ended.</summary>
    public static async Task LetWriteAsync(params Process[] processes)
    {
        foreach (var process in processes)
            await process.StandardInput.WriteLineAsync("go");
        foreach (var process in processes)
        {
            await process.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromMinutes(2)).Token);
            Assert.That(process.ExitCode, Is.Zero);
        }
    }

    /// <summary>Checks that all lines of the processes "first" and "second" are there, and that they wrote at the same time.</summary>
    public static void CheckLines(string text, int lines)
    {
        var written = lineOfProcess().Matches(text).Select(m => (Name: m.Groups["name"].Value, Number: int.Parse(m.Groups["number"].Value))).ToList();
        foreach (var name in new[] { "first", "second" })
            Assert.That(written.Where(w => w.Name == name).Select(w => w.Number).Order().SequenceEqual(Enumerable.Range(0, lines)), Is.True, name);
        Assert.That(text.Split('\n').SkipLast(1).Select(l => LogLineFormat.TryRead(l, out _)), Is.All.True, "no line is torn");
        Assert.That(written.Zip(written.Skip(1)).Count(w => w.First.Name != w.Second.Name), Is.GreaterThan(10), "both wrote at the same time");
    }

    /// <summary>What the process does.</summary>
    public static void Write(string folder, string name, int lines)
    {
        using var writer = CreateWriter(folder, new LogFileSettings { MaxFileSize = "50kb", MaxFiles = 1000 });
        using var log = new LoggerConfiguration().WriteTo.Sink(writer.Open()).CreateLogger();
        Console.WriteLine(writer.Problem?.ToString() ?? (writer.HasNoTurns ? ReadyWithoutTurns : Ready));
        Console.ReadLine();
        for (var i = 0; i < lines; i++)
        {
            log.Information("Line {Number} of {Name} has some words to fill the file", i, name);
            // On a busy computer one process could write everything before the other one gets its turn.
            if (i % 50 == 0)
                Thread.Sleep(1);
        }
    }

    public static LogFileWriter CreateWriter(string? folder, LogFileSettings? settings = null, TimeProvider? clock = null, string server = "web-1")
    {
        var application = new ApplicationName("Shop");
        return new LogFileWriter(new LogFolder(folder), Options.Create(settings ?? new LogFileSettings()), application, new LogFileName(application),
            new ServerName(Options.Create(new ServerSettings { ServerName = server })),
            Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = Path.GetTempPath() }).Environment,
            clock ?? TimeProvider.System);
    }

    [GeneratedRegex("Line (?<number>[0-9]+) of \"?(?<name>first|second)\"? has some words to fill the file\n")]
    private static partial Regex lineOfProcess();
}
