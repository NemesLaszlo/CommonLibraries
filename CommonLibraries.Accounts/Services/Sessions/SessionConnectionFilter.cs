using System.Collections.Concurrent;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Sessions;

/// <summary>
/// Closes SignalR connections whose session has ended, or whose user has lost a permission. SignalR looks at the user only when a
/// connection starts, and keeps the permissions from then.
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
            _connections[caller.ConnectionId] = new Connection(caller, session, SignedInUser.PermissionsOf(caller.User));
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
            && connection.ReasonToClose(await store.FindAsync(connection.Session, isUse: true, caller.ConnectionAborted)) is { } reason)
        {
            close([(connection, reason)]);
            throw new HubException($"The connection is closed, because {reason}.");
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
                await CheckAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "The sessions of open connections could not be checked, so a connection can stay open after its session " +
                    "has ended. Check that the database can be reached; the next try is in {Interval}", interval);
            }
    }

    /// <summary>Closes connections that may not stay open.</summary>
    internal async Task CheckAsync(CancellationToken cancelToken)
    {
        // SignalR does not always report the end of a connection, for example when it breaks while it starts.
        foreach (var (id, _) in _connections.Where(c => c.Value.Caller.ConnectionAborted.IsCancellationRequested))
            _connections.TryRemove(id, out _);
        Connection[] connections = [.. _connections.Values];
        if (connections.Length == 0)
            return;
        var users = (await store.ReadAsync(connections.Select(c => c.Session), cancelToken)).ToDictionary(u => u.SessionId);
        var ended = new List<(Connection, string)>();
        foreach (var connection in connections)
            if (connection.ReasonToClose(users.GetValueOrDefault(connection.Session)) is { } reason)
                ended.Add((connection, reason));
        if (ended.Count > 0)
            close(ended);
    }

    private void close(List<(Connection Connection, string Reason)> ended)
    {
        // Clients connect again at once, and this server may still remember the sessions as they were.
        var sessions = ended.Select(e => e.Connection.Session).ToHashSet();
        store.Forget(user => sessions.Contains(user.SessionId));
        foreach (var (connection, reason) in ended)
        {
            log.LogInformation("Connection {Connection} is closed, because {Reason}", connection.Caller.ConnectionId, reason);
            connection.Caller.Abort();
        }
    }

    private sealed record Connection(HubCallerContext Caller, Guid Session, string[] Permissions)
    {
        /// <summary>Null while the connection may stay open.</summary>
        public string? ReasonToClose(SignedInUser? user) =>
            user == null ? "the session has ended" : Permissions.All(user.Permissions.Contains) ? null : "the user has lost a permission";
    }
}
