using CommonLibraries.Administration.Models.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Administration.Services.Audit;

/// <summary>
/// Writes down when a server has started and when it stops. The application matters more than these entries: it runs and stops without
/// them when the database is away.
/// </summary>
internal sealed class ApplicationAudit(IServiceScopeFactory scopes, ILogger<ApplicationAudit> log) : IHostedLifecycleService
{
    // Whoever stops an application often ends it by force after some seconds.
    private static readonly TimeSpan longest = TimeSpan.FromSeconds(5);

    private bool _started;

    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Called when all services have started, and not when one of them failed, such as the web server without its port.</summary>
    public Task StartedAsync(CancellationToken cancellationToken)
    {
        _started = true;
        return addAsync(AdministrationAuditKind.ApplicationStarted, cancellationToken);
    }

    public Task StoppingAsync(CancellationToken cancellationToken) =>
        _started ? addAsync(AdministrationAuditKind.ApplicationStopped, cancellationToken) : Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task addAsync(AdministrationAuditKind kind, CancellationToken cancelToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
        limit.CancelAfter(longest);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IAuditService>().Add(kind);
            await scope.ServiceProvider.GetRequiredService<IAdministrationDbContext>().SaveChangesAsync(limit.Token);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "The audit has no entry {Kind} of this server, because the database did not take it. The application goes on. " +
                "Check that the database can be reached and has the table AuditEntries", kind);
        }
    }
}
