using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.TestHost;

namespace CommonLibraries.Tests.Accounts.Middlewares;

public class ForwardedRequestsTests
{
    private const string Proxy = "10.1.2.3";
    private const string Believed = "203.0.113.7 https app.example.com https://app.example.com";

    private AccountsDatabase _database = null!;
    private TestLog _log = null!;

    [SetUp]
    public void Start() => (_database, _log) = (new AccountsDatabase(), new TestLog());

    [TearDown]
    public async Task Stop()
    {
        await _database.DisposeAsync();
        _log.Dispose();
    }

    [TestCase(Proxy, Proxy, Believed)]
    [TestCase("10.0.0.0/8", Proxy, Believed)]
    [TestCase("10.0.0.0/8", "::ffff:10.1.2.3", Believed)]
    [TestCase("fd00::/8", "fd00::1", Believed)]
    [TestCase("10.0.0.0/8", "192.0.2.1", "192.0.2.1 http localhost http://localhost")]
    [TestCase(Proxy, "127.0.0.1", "127.0.0.1 http localhost http://localhost")]
    [TestCase(Proxy, "::1", "::1 http localhost http://localhost")]
    [TestCase(null, "127.0.0.1", "127.0.0.1 http localhost http://localhost")]
    [TestCase(Proxy, null, " http localhost http://localhost")]
    public async Task Headers_count_from_trusted_proxies_only(string? trusted, string? sender, string expected) =>
        Assert.That(await seen(trusted, sender, "203.0.113.7"), Is.EqualTo(expected));

    [TestCase("1.1.1.1, 203.0.113.7")]
    [TestCase("1.1.1.1, 203.0.113.7, 10.9.9.9")]
    public async Task A_visitor_cannot_choose_an_address(string forwardedFor) =>
        Assert.That(await seen("10.0.0.0/8", Proxy, forwardedFor), Does.StartWith("203.0.113.7 "));

    [Test]
    public async Task The_public_address_from_the_settings_wins()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, new() { ["HttpSettings:PublicUrl"] = "https://App.example.com:443/shop/" });
        using var client = app.GetTestClient();
        Assert.That(await client.GetStringAsync("seen"), Does.EndWith(" https://app.example.com/shop"));
    }

    [TestCase("192.0.2.1", "192.0.2.1 are ignored, because it is not a known proxy")]
    [TestCase(null, "a connection without an address, such as a Unix socket, are ignored. All visitors count as one address, so wrong " +
        "passwords of one can make the others wait. Let the proxy connect over TCP")]
    public async Task An_unknown_proxy_is_reported_once(string? sender, string warning)
    {
        await using var app = await AccountsTestApp.StartAsync(_database, sender: sender, log: _log);
        using var client = app.GetTestClient();
        await client.GetStringAsync("seen");
        Assert.That(_log.Text, Does.Not.Contain("Forwarded headers from"));
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");
        for (var i = 0; i < 3; i++)
            await client.GetStringAsync("seen");
        Assert.That(_log.Text.Split('\n').Where(l => l.Contains("Forwarded headers from")).Single(), Does.StartWith($"Warning: Forwarded headers from {warning}"));
    }

    private async Task<string> seen(string? trusted, string? sender, string forwardedFor)
    {
        await using var app = await AccountsTestApp.StartAsync(_database, trusted == null ? [] : new() { ["HttpSettings:TrustedProxies:0"] = trusted }, sender);
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", "app.example.com");
        return await client.GetStringAsync("seen");
    }
}
