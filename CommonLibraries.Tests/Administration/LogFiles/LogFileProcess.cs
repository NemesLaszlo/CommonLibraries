using System.Diagnostics;
using CommonLibraries.Administration.Services;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>A process that writes log files.</summary>
internal static class LogFileProcess
{
    public const string Ready = "ready";
    public const string NameTaken = "ready, but the name is taken";

    /// <summary>The command of a process that opens its log file, and waits for a line of input before it writes.</summary>
    /// <param name="program">The assembly of the tests.</param>
    /// <param name="folder">The folder of the files.</param>
    /// <param name="server">The name of the server.</param>
    /// <param name="lines">How many lines.</param>
    public static string[] CommandOf(string program, string folder, string server, int lines) =>
        ["dotnet", "exec", program, folder, server, $"{lines}"];

    /// <summary>Starts a process, and waits until it says that it is ready.</summary>
    public static async Task<Process> StartAsync(string[] command, string expected = Ready)
    {
        var process = Process.Start(new ProcessStartInfo(command[0], command[1..]) { RedirectStandardInput = true, RedirectStandardOutput = true })!;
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

    /// <summary>What the process does.</summary>
    public static async Task WriteAsync(string folder, string server, int lines)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(LogTestFolder.EntryOf(folder));
        builder.Common().ConfigureStandardLogging();
        builder.Services.AddSingleton(new LogServer(server));
        await using var app = builder.Build();
        app.Logger.LogInformation("The log starts");

        var target = new LogFileTarget(builder.Configuration, new ServerName(Options.Create(new ServerSettings { ServerName = server })));
        using var check = new LogFileCheck(target, app.Services);
        check.Run();
        Console.WriteLine(check.Problem?.Message ?? (check.IsNameTaken ? NameTaken : Ready));
        Console.ReadLine();
        for (var i = 0; i < lines; i++)
            app.Logger.LogInformation("Line {Number} of {Server}", i, server);
    }
}
