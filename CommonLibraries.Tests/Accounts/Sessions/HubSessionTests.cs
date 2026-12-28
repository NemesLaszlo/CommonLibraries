using System.Net;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Accounts.Sessions;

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
    public async Task A_connection_ends_when_the_account_is_deleted_on_another_server()
    {
        await using var first = await start("00:00:03");
        await using var second = await start("00:00:03");
        var cookie = await second.SignInAsync((await _database.AddAccountAsync()).Id);
        await using var connection = connect(first, cookie);
        var closed = closeOf(connection);
        await connection.StartAsync();
        using var deleted = await second.SendAsync(HttpMethod.Delete, "api/account/me", cookie);
        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        await closed.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(await first.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task After_the_end_the_filter_refuses_calls_over_a_WebSocket_and_the_login_those_that_are_requests()
    {
        using var log = new TestLog();
        // The timer would come in an hour.
        await using var app = await start("01:00:00", log);
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        await using var connection = connect(app, cookie);
        var closed = closeOf(connection);
        await connection.StartAsync();
        Assert.That(await connection.InvokeAsync<string>("Echo", "in"), Is.EqualTo("in"));
        (await app.SendAsync(HttpMethod.Delete, "api/account/sessions", cookie)).Dispose();
        var refused = await Assert.CatchAsync(() => connection.InvokeAsync<string>("Echo", "out"));
        if (transport != HttpTransportType.WebSockets)
            Assert.That(refused!.Message, Does.Contain("401"));
        await closed.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(log.Text.Contains("is closed, because the session has ended"), Is.EqualTo(transport == HttpTransportType.WebSockets));
    }

    [Test]
    public async Task A_connection_ends_when_the_user_loses_a_permission()
    {
        using var log = new TestLog();
        await using var app = await start("00:00:01", log);
        var cookie = await app.SignInAsync((await _database.AddAccountAsync("ada", "SuperAdmin", "StockReader")).Id);
        await using var connection = connect(app, cookie);
        var closed = closeOf(connection);
        await connection.StartAsync();
        await using var db = _database.Open();
        await db.AccountPermissions.Where(p => p.Permission == "SuperAdmin").ExecuteDeleteAsync();
        await closed.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(log.Text, Does.Contain("is closed, because the user has lost a permission").And.Not.Contain("the session has ended"));
    }

    [Test]
    public async Task A_call_counts_as_use_and_an_open_connection_does_not()
    {
        await using var app = await start("00:00:01");
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        await using var db = _database.Open();
        var longAgo = DateTime.UtcNow.AddMinutes(-6);
        await db.AccountSessions.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastSeen, longAgo));
        await using var connection = connect(app, cookie);
        await connection.StartAsync();
        await Task.Delay(2500);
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

    [Test]
    public async Task Who_connects_again_after_losing_a_permission_is_without_it()
    {
        await using var app = await start("00:00:03");
        var cookie = await app.SignInAsync((await _database.AddAccountAsync("ada", "SuperAdmin")).Id);
        await using var connection = connect(app, cookie);
        var closed = closeOf(connection);
        await connection.StartAsync();
        Assert.That(await connection.InvokeAsync<string>("ForAdministrators"), Is.EqualTo("in"));
        await using var db = _database.Open();
        await db.AccountPermissions.ExecuteDeleteAsync();
        await closed.WaitAsync(TimeSpan.FromSeconds(10));
        // At once, when the server could still remember the permission.
        await using var again = connect(app, cookie);
        await again.StartAsync();
        Assert.That(await again.InvokeAsync<string>("Echo", "in"), Is.EqualTo("in"));
        Assert.That(() => again.InvokeAsync<string>("ForAdministrators"), Throws.Exception);
    }

    [Test]
    public async Task An_incomplete_profile_is_refused_by_hubs_and_their_methods()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, accounts: a => a.UseProfile<NewMember, MemberProfile>());
        var ada = await _database.AddAccountAsync();
        var cookie = await app.SignInAsync(ada.Id);
        await using var closedHub = connect(app, cookie);
        Assert.That((await Assert.CatchAsync(() => closedHub.StartAsync()))!.Message, Does.Contain("403"));
        await using var open = connect(app, cookie, path: "open");
        await open.StartAsync();
        Assert.That(() => open.InvokeAsync<string>("ForMembers"), Throws.InstanceOf<HubException>().With.Message.Contains("unauthorized"));
        Assert.That(await open.InvokeAsync<string>("ForNewMembers"), Is.EqualTo("in"));
        await using var welcome = connect(app, cookie, path: "welcome");
        await welcome.StartAsync();
        Assert.That(await welcome.InvokeAsync<string>("ForMembers"), Is.EqualTo("in"), "the whole hub allows it");
        await _database.AddAsync(new Member { AccountId = ada.Id });
        Assert.That(await open.InvokeAsync<string>("ForMembers"), Is.EqualTo("in"));
    }

    private Task<WebApplication> start(string checkInterval, TestLog? log = null) =>
        AccountsTestApp.StartAsync(_database, new() { ["SessionCheckInterval"] = checkInterval }, log: log);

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

    private HubConnection connect(WebApplication app, string cookie, string origin = "http://localhost", bool skipNegotiation = false,
        string path = "hubs/test") =>
        new HubConnectionBuilder().WithUrl($"http://localhost/{path}", transport, options =>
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
