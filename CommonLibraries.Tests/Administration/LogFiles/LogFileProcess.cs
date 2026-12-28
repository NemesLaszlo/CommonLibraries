using System.Diagnostics;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Services;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>A process that writes log files.</summary>
internal static class LogFileProcess
{
    private const string Ready = "ready";

    /// <summary>Starts a process that opens its log file, and waits for a line of input before it writes.</summary>
    /// <param name="folder">The folder of the files.</param>
    /// <param name="name">What each line says.</param>
    /// <param name="lines">How many lines.</param>
    /// <param name="ownSession">True to start it as Linux starts a service.</param>
    public static async Task<Process> StartAsync(string folder, string name, int lines, bool ownSession)
    {
        string[] command = [.. ownSession ? new[] { "setsid", "--wait" } : [], "dotnet", "exec", typeof(LogFileProcess).Assembly.Location, folder, name, $"{lines}"];
        var start = new ProcessStartInfo(command[0], command[1..])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };
        var process = Process.Start(start)!;
        Assert.That(await process.StandardOutput.ReadLineAsync(), Is.EqualTo(Ready));
        return process;
    }

    /// <summary>What the process does.</summary>
    public static void Write(string folder, string name, int lines)
    {
        using var writer = CreateWriter(folder, new LogFileSettings { MaxFileSize = "50kb", MaxFiles = 1000 });
        using var log = new LoggerConfiguration().WriteTo.Sink(writer.Open()).CreateLogger();
        Console.WriteLine(writer.Problem?.ToString() ?? Ready);
        Console.ReadLine();
        for (var i = 0; i < lines; i++)
            log.Information("Line {Number} of {Name} has some words to fill the file", i, name);
    }

    public static LogFileWriter CreateWriter(string? folder, LogFileSettings? settings = null, TimeProvider? clock = null, string server = "web-1")
    {
        var application = new ApplicationName("Shop");
        return new LogFileWriter(new LogFolder(folder), Options.Create(settings ?? new LogFileSettings()), application, new LogFileName(application),
            new ServerName(Options.Create(new ServerSettings { ServerName = server })),
            Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = Path.GetTempPath() }).Environment,
            clock ?? TimeProvider.System);
    }
}
