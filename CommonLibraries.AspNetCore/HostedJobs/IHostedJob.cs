using Microsoft.Extensions.Options;

namespace CommonLibraries.AspNetCore.HostedJobs;

/// <summary>A job that runs on a schedule. There is one instance; it runs one at a time.</summary>
/// <typeparam name="TSettings">The settings of the job.</typeparam>
public interface IHostedJob<TSettings> where TSettings : HostedJobSettings
{
    /// <summary>The name in the log.</summary>
    string Name { get; }

    /// <summary>The settings, usually the <see cref="IOptionsMonitor{TOptions}"/> from the constructor.</summary>
    IOptionsMonitor<TSettings> GetSettings();

    /// <summary>Does the work. An exception is logged and does not stop the schedule.</summary>
    /// <param name="settings">The settings at the start of this run.</param>
    /// <param name="services">Services of this run, such as a database context.</param>
    /// <param name="cancelToken">Cancelled when the application stops.</param>
    Task Run(TSettings settings, IServiceProvider services, CancellationToken cancelToken);
}
