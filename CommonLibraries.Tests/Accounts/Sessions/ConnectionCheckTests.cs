using System.Security.Claims;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Sessions;

public class ConnectionCheckTests
{
    /// <summary>A connection whose end SignalR never reports.</summary>
    private sealed class LostConnection(ClaimsPrincipal user) : HubCallerContext
    {
        public int Aborts { get; private set; }

        public override string ConnectionId => "lost";

        public override string? UserIdentifier => null;

        public override ClaimsPrincipal? User => user;

        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();

        public override IFeatureCollection Features { get; } = new FeatureCollection();

        public override CancellationToken ConnectionAborted => new(Aborts > 0);

        public override void Abort() => Aborts++;
    }

    [Test]
    public async Task A_connection_that_is_gone_is_closed_once()
    {
        await using var database = new AccountsDatabase();
        await using var app = await AccountsTestApp.StartAsync(database, new() { ["SessionCheckInterval"] = "01:00:00" });
        var filter = app.Services.GetRequiredService<SessionConnectionFilter>();
        // There is no such session.
        var user = new SignedInUser(Guid.NewGuid(), Guid.NewGuid(), "ada", [], default, default, default);
        var connection = new LostConnection(user.ToPrincipal());
        using var hub = new TestHub();
        await filter.OnConnectedAsync(new HubLifetimeContext(connection, app.Services, hub), _ => Task.CompletedTask);
        for (var i = 0; i < 3; i++)
            await filter.CheckAsync(CancellationToken.None);
        Assert.That(connection.Aborts, Is.EqualTo(1));
    }
}
