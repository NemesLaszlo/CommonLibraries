using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services;

/// <summary>Stops the start when a step was forgotten, and writes into the log what is switched on.</summary>
internal sealed class AccountsStart(IOptions<LoginSettings> settings, IOptionsMonitor<LocalLoginSettings> local, ILogger<AccountsStart> log) : IHostedLifecycleService
{
    /// <summary>Set by <c>UseAccounts</c>.</summary>
    public bool IsUsed { get; set; }

    /// <summary>Set by <c>InitializeAccountsAsync</c>.</summary>
    public bool IsInitialized { get; set; }

    public Task StartingAsync(CancellationToken cancellationToken)
    {
        if (!IsInitialized)
            throw new InvalidOperationException("Accounts are not prepared: call app.Services.InitializeAccountsAsync() after the migration " +
                "and before the application runs.");
        // Settings with a wrong name are not refused, but here somebody can see that they do nothing. An administrator may have closed the
        // registration while the application ran, and only the monitor knows that.
        log.LogInformation("Login methods: {Methods}. Registration is {Registration}", string.Join(", ", settings.Value.EnabledMethods),
            local.CurrentValue is { Enabled: true, AllowRegistration: true } ? "open" : "closed");
        return Task.CompletedTask;
    }

    // Not earlier: an application with a Startup class builds its pipeline while the server starts.
    public Task StartedAsync(CancellationToken cancellationToken) => IsUsed
        ? Task.CompletedTask
        : throw new InvalidOperationException("Requests from other sites would not be refused: call app.Common().UseAccounts() first in the pipeline.");

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
