using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.Services.LifeTimeEvents;

internal sealed class LifetimeEventsHostedService(ILogger<LifetimeEventsHostedService> log, IHostApplicationLifetime lifetime,
    IServiceProvider services, ILifeTimeEvents events) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        lifetime.ApplicationStarted.Register(() => raise("started", events.OnStarted));
        lifetime.ApplicationStopping.Register(() => raise("stopping", events.OnStopping));
        lifetime.ApplicationStopped.Register(() => raise("stopped", events.OnStopped));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void raise(string state, Action<IServiceProvider>? action)
    {
        log.LogInformation("Application {State}", state);
        action?.Invoke(services);
    }
}
