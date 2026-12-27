using System.Collections.Concurrent;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Sessions;

/// <summary>
/// Closes SignalR connections whose session has ended, or whose user has lost a role. SignalR looks at the user only when a
/// connection starts, and keeps the roles from then.
/// </summary>
internal sealed class SessionConnectionFilter(SessionStore store, IOptions<LoginSettings> settings, ILogger<SessionConnectionFilter> log)
    : BackgroundService, IHubFilter
{
    private readonly ConcurrentDictionary<string, Connection> _connections = new();

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        var caller = context.Context;
        // Remembered now: with long polling, each request brings a user of its own.
        if (SignedInUser.SessionOf(caller.User) is { } session)
            _connections[caller.ConnectionId] = new Connection(caller, session, SignedInUser.RolesOf(caller.User));
        try
        {
            await next(context);
        }
        catch
        {
            // SignalR does not report the end of a connection that failed to start.
            _connections.TryRemove(caller.ConnectionId, out _);
            throw;
        }
    }

    public Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        _connections.TryRemove(context.Context.ConnectionId, out _);
        return next(context, exception);
    }

    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var caller = invocationContext.Context;
        if (_connections.TryGetValue(caller.ConnectionId, out var connection)
            && !connection.IsAllowedFor(await store.FindAsync(connection.Session, isUse: true, caller.ConnectionAborted)))
        {
            close(connection);
            throw new HubException("The session has ended.");
        }
        return await next(invocationContext);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = settings.Value.SessionCheckInterval;
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            try
            {
                await checkAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "The sessions of open connections could not be checked, so a connection can stay open after its session " +
                    "has ended. Check that the database can be reached; the next try is in {Interval}", interval);
            }
    }

    private async Task checkAsync(CancellationToken cancelToken)
    {
        Connection[] connections = [.. _connections.Values];
        if (connections.Length == 0)
            return;
        var users = (await store.ReadAsync(connections.Select(c => c.Session), cancelToken)).ToDictionary(u => u.SessionId);
        foreach (var connection in connections.Where(c => !c.IsAllowedFor(users.GetValueOrDefault(c.Session))))
            close(connection);
    }

    private void close(Connection connection)
    {
        log.LogInformation("Connection {Connection} is closed, because its session has ended or its user has lost a role",
            connection.Caller.ConnectionId);
        // Clients connect again at once, and this server may still remember the session as it was.
        store.Forget(user => user.SessionId == connection.Session);
        connection.Caller.Abort();
    }

    private sealed record Connection(HubCallerContext Caller, Guid Session, string[] Roles)
    {
        public bool IsAllowedFor(SignedInUser? user) => user != null && Roles.All(user.Roles.Contains);
    }
}
