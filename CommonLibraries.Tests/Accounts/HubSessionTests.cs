using System.Net;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Accounts;

/// <summary>Open SignalR connections, with each transport.</summary>
[TestFixture(HttpTransportType.WebSockets)]
[TestFixture(HttpTransportType.ServerSentEvents)]
[TestFixture(HttpTransportType.LongPolling)]
public class HubSessionTests(HttpTransportType transport)
{
    private AccountsDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AccountsDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task A_connection_ends_when_the_session_ends_on_another_server()
    {
        await using var first = await start("00:00:03");
        await using var second = await start("00:00:03");
        var cookie = await second.SignInAsync((await _database.AddAccountAsync()).Id);
        await using var connection = connect(first, cookie);
        var closed = closeOf(connection);
        await connection.StartAsync();
        Assert.That(await connection.InvokeAsync<string>("Echo", "in"), Is.EqualTo("in"));

        (await second.SendAsync(HttpMethod.Post, "api/account/logout", cookie)).Dispose();
        await closed.WaitAsync(TimeSpan.FromSeconds(10));
        // At once, when the first server could still remember the session.
        await using var again = connect(first, cookie);
        var refused = await Assert.CatchAsync<HttpRequestException>(() => again.StartAsync());
        Assert.That(refused!.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task A_call_after_the_end_is_refused_at_once()
    {
        // The timer would come in an hour.
        await using var app = await start("01:00:00");
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        await using var connection = connect(app, cookie);
        var closed = closeOf(connection);
        await connection.StartAsync();
        Assert.That(await connection.InvokeAsync<string>("Echo", "in"), Is.EqualTo("in"));
        (await app.SendAsync(HttpMethod.Delete, "api/account/sessions", cookie)).Dispose();
        Assert.That(() => connection.InvokeAsync<string>("Echo", "out"), Throws.Exception);
        await closed.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Test]
    public async Task A_connection_ends_when_the_user_loses_a_role()
    {
        await using var app = await start("00:00:00.2");
        var cookie = await app.SignInAsync((await _database.AddAccountAsync("ada", "Admin", "Member")).Id);
        await using var connection = connect(app, cookie);
        var closed = closeOf(connection);
        await connection.StartAsync();
        await using var db = _database.Open();
        await db.AccountRoles.Where(r => r.Role == "Admin").ExecuteDeleteAsync();
        await closed.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Test]
    public async Task A_call_counts_as_use_and_an_open_connection_does_not()
    {
        await using var app = await start("00:00:00.2");
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        await using var db = _database.Open();
        var longAgo = DateTime.UtcNow.AddMinutes(-6);
        await db.AccountSessions.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastSeen, longAgo));
        await using var connection = connect(app, cookie);
        await connection.StartAsync();
        await Task.Delay(1000);
        Assert.That(await db.AccountSessions.Select(s => s.LastSeen).SingleAsync(), Is.EqualTo(longAgo), "after several checks");
        Assert.That(await connection.InvokeAsync<string>("Echo", "still here"), Is.EqualTo("still here"));
        Assert.That(await db.AccountSessions.Select(s => s.LastSeen).SingleAsync(), Is.GreaterThan(longAgo));
    }

    [Test]
    public async Task Another_site_cannot_start_a_connection([Values] bool negotiate)
    {
        if (!negotiate && transport != HttpTransportType.WebSockets)
            Assert.Ignore("Only a WebSocket can start without the first request.");
        await using var app = await start("01:00:00");
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        await using var connection = connect(app, cookie, "https://evil.example.com", !negotiate);
        var refused = await Assert.CatchAsync(() => connection.StartAsync());
        Assert.That(refused!.ToString(), Does.Contain("403"));
    }

    private Task<WebApplication> start(string checkInterval) =>
        AccountsTestApp.StartAsync(_database, new() { ["SessionCheckInterval"] = checkInterval });

    private static Task closeOf(HubConnection connection)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };
        return closed.Task;
    }

    private HubConnection connect(WebApplication app, string cookie, string origin = "http://localhost", bool skipNegotiation = false) =>
        new HubConnectionBuilder().WithUrl("http://localhost/hubs/test", transport, options =>
        {
            var server = app.GetTestServer();
            options.SkipNegotiation = skipNegotiation;
            options.Headers["Cookie"] = cookie;
            options.Headers["Origin"] = origin;
            options.HttpMessageHandlerFactory = _ => server.CreateHandler();
            options.WebSocketFactory = async (context, cancelToken) =>
            {
                var client = server.CreateWebSocketClient();
                client.ConfigureRequest = request =>
                {
                    request.Headers.Cookie = cookie;
                    request.Headers.Origin = origin;
                };
                return await client.ConnectAsync(context.Uri, cancelToken);
            };
        }).Build();
}
