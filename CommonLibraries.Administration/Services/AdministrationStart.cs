using Microsoft.Extensions.Hosting;

namespace CommonLibraries.Administration.Services;

/// <summary>Stops the start when <c>InitializeAdministrationAsync</c> was forgotten.</summary>
internal sealed class AdministrationStart : IHostedLifecycleService
{
    /// <summary>Set by <c>InitializeAdministrationAsync</c>.</summary>
    public bool IsInitialized { get; set; }

    public Task StartingAsync(CancellationToken cancellationToken) => IsInitialized
        ? Task.CompletedTask
        : throw new InvalidOperationException("The administration is not prepared, so saved settings would not count: call " +
            "app.Services.InitializeAdministrationAsync() after the migration and before the application runs.");

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
