using CommonLibraries.AspNetCore.HostedJobs;
using CommonLibraries.AspNetCore.HostedJobs.Infra;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommonLibraries;

public partial class CommonServicesBuilder
{
    /// <summary>Registers a job. It runs once <see cref="CommonInitBuilder.InitializeHostedJobs"/> was called.</summary>
    public void AddHostedJob<TImplementation, TSettings>()
        where TImplementation : class, IHostedJob<TSettings> where TSettings : HostedJobSettings =>
        AddHostedJob<TImplementation, TImplementation, TSettings>();

    /// <summary>Registers a job under an interface, through which other services can reach it.</summary>
    public void AddHostedJob<TInterface, TImplementation, TSettings>()
        where TInterface : class, IHostedJob<TSettings> where TImplementation : class, TInterface where TSettings : HostedJobSettings
    {
        services.TryAddSingleton<HostedJobInitService>();
        services.AddSingleton<TInterface, TImplementation>();
        services.AddHostedService<HostedJobWrapperService<TInterface, TSettings>>();
    }
}

public partial class CommonInitBuilder
{
    /// <summary>Starts the schedules. Call it when the application is ready for its jobs, for example after the migration.</summary>
    public void InitializeHostedJobs() => builder.ApplicationServices.GetService<HostedJobInitService>()?.Initialize();
}
