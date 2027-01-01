using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using CommonLibraries.Administration.Models.Status;
using Microsoft.Extensions.Hosting;

namespace CommonLibraries.Administration.Services.Status.Sources;

/// <summary>Which application runs, on what, and since when.</summary>
internal sealed class ApplicationStatus(IHostEnvironment environment, RequestCounter requests, TimeProvider clock) : IStatusSource
{
    private const string Section = "Application";

    private static readonly string version =
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

    public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken)
    {
        using var process = Process.GetCurrentProcess();
        var started = process.StartTime.ToUniversalTime();
        return Task.FromResult<IReadOnlyList<StatusLine>>(
        [
            StatusLine.Text(Section, "Name", environment.ApplicationName),
            StatusLine.Text(Section, "Version", version),
            StatusLine.Text(Section, "Environment", environment.EnvironmentName),
            StatusLine.Time(Section, "Started", started),
            StatusLine.Duration(Section, "RunningFor", clock.GetUtcNow().UtcDateTime - started),
            StatusLine.Number(Section, "Requests", requests.Total),
            StatusLine.Text(Section, "Runtime", RuntimeInformation.FrameworkDescription),
            StatusLine.Text(Section, "OperatingSystem", RuntimeInformation.OSDescription),
            StatusLine.Text(Section, "Architecture", $"{RuntimeInformation.ProcessArchitecture}"),
            StatusLine.Text(Section, "User", Environment.UserName),
            StatusLine.Number(Section, "Processors", Environment.ProcessorCount),
            StatusLine.Number(Section, "MemoryBytes", process.WorkingSet64),
            // In a container, this is its limit and not the memory of the computer.
            StatusLine.Number(Section, "MemoryLimitBytes", GC.GetGCMemoryInfo().TotalAvailableMemoryBytes)
        ]);
    }
}
