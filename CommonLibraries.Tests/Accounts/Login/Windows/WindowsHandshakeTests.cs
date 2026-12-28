using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Principal;
using CommonLibraries.Tests.Accounts.Login.Directory;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Login.Windows;

/// <summary>
/// What ASP.NET Core and the application say to each other over a real connection. On Windows, the user who runs the tests signs in; that is
/// NTLM, because this computer checks the account itself.
/// </summary>
[Parallelizable(ParallelScope.All)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class WindowsHandshakeTests : IAsyncDisposable
{
    private const string Path = "api/account/login/windows";

    private readonly DirectoryTestApp _test = new();

    public async ValueTask DisposeAsync()
    {
        await _test.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Test]
    [Platform("Win")]
    [SupportedOSPlatform("windows")]
    public async Task The_user_of_this_computer_signs_in([Values] bool isKnown)
    {
        using var me = WindowsIdentity.GetCurrent();
        _test.Directory.Set("1", "ada");
        _test.Directory.WindowsAccounts[isKnown ? me.User!.Value : "S-1-5-21-1-2-3-1104"] = "1";
        await using var app = await startAsync();
        using var client = clientOf(app, new HttpClientHandler { UseDefaultCredentials = true, AllowAutoRedirect = false, UseCookies = false });
        using var response = await client.GetAsync(Path);
        Assert.That(response.Headers.Location?.PathAndQuery, Is.EqualTo(isKnown ? "/" : "/sign-in?provider=windows&error=unknownWindowsAccount"), _test.Log.Text);
        Assert.That(response.Headers.Contains("Set-Cookie"), Is.EqualTo(isKnown));
        Assert.That(await _test.EventsAsync(), Is.EqualTo(isKnown ? ["Created self"] : Array.Empty<string>()));
    }

    [Test]
    [Platform("Win")]
    [SupportedOSPlatform("windows")]
    public async Task The_next_request_of_the_connection_is_nobodys()
    {
        using var me = WindowsIdentity.GetCurrent();
        _test.Directory.Set("1", "ada");
        _test.Directory.WindowsAccounts[me.User!.Value] = "1";
        await using var app = await startAsync();
        var connections = 0;
        var handler = new SocketsHttpHandler
        {
            // The handshake stays on one connection, and so does everything after it.
            MaxConnectionsPerServer = 1,
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectCallback = async (context, cancelToken) =>
            {
                Interlocked.Increment(ref connections);
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(context.DnsEndPoint, cancelToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
        };
        using var client = clientOf(app, handler);
        // By hand, because HttpClient would answer the second time too.
        using var windows = new NegotiateAuthentication(new NegotiateAuthenticationClientOptions
        {
            Package = "NTLM",
            TargetName = "HTTP/127.0.0.1"
        });
        using var asked = await sendAsync(client, Path, windows.GetOutgoingBlob((string?)null, out _));
        Assert.That(asked.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using var entered = await sendAsync(client, Path, windows.GetOutgoingBlob(asked.Headers.WwwAuthenticate.Single().Parameter, out _));
        Assert.That(entered.Headers.Location?.PathAndQuery, Is.EqualTo("/"), _test.Log.Text);

        using var next = await sendAsync(client, Path, null);
        Assert.That(next.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using var member = await sendAsync(client, "test/member", null);
        Assert.That(member.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(connections, Is.EqualTo(1));
    }

    [Test]
    public async Task What_is_not_a_windows_account_is_asked_for_again()
    {
        await using var app = await startAsync();
        using var client = clientOf(app, new SocketsHttpHandler { AllowAutoRedirect = false });
        using var response = await sendAsync(client, Path, "bm90aGluZw==");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), _test.Log.Text);
        Assert.That(response.Headers.WwwAuthenticate.ToString(), Is.EqualTo("Negotiate"));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Back to the sign-in page"));
        Assert.That(_test.Log.Text, Does.Contain("A Windows account was not accepted").Or.Contain("A Windows account could not be checked"));
        Assert.That(_test.Log.Text, Does.Not.Contain("bm90aGluZw"));
    }

    [Test]
    public async Task Other_addresses_do_not_look_at_windows_accounts()
    {
        await using var app = await startAsync();
        using var client = clientOf(app, new SocketsHttpHandler { AllowAutoRedirect = false });
        using var open = await sendAsync(client, "test/public", "bm90aGluZw==");
        Assert.That(open.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var member = await sendAsync(client, "test/member", "bm90aGluZw==");
        Assert.That(member.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(member.Headers.WwwAuthenticate, Is.Empty);
        Assert.That(_test.Log.Text, Does.Not.Contain("A Windows account"));
    }

    /// <summary>Starts an application that listens on a port, because a server in memory has no connections.</summary>
    private Task<WebApplication> startAsync() => _test.StartAsync(new()
    {
        ["Directory:Enabled"] = "false",
        ["Directory:LdapRoot"] = "DC=corp,DC=example,DC=com",
        ["Windows:Enabled"] = "true",
        ["Windows:Domain"] = "corp.example.com"
    }, more: services =>
    {
        // The one in memory came last. Behind it is the usual one.
        services.Remove(services.Last(s => s.ServiceType == typeof(IServer)));
        services.Configure<KestrelServerOptions>(kestrel => kestrel.Listen(IPAddress.Loopback, 0));
    });

    private static HttpClient clientOf(WebApplication app, HttpMessageHandler handler) => new(handler) { BaseAddress = new Uri(app.Urls.Single() + "/") };

    private static async Task<HttpResponseMessage> sendAsync(HttpClient client, string path, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Negotiate", token);
        return await client.SendAsync(request);
    }
}
