using System.Net;
using System.Net.Sockets;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Tests.Infrastructure;
using CommonLibraries.Tests.Live;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>The login endpoint with OpenLDAP, and with Samba as a domain controller. compose.yaml starts them.</summary>
[Category("Live")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[TestFixture(DirectoryType.OpenLdap)]
[TestFixture(DirectoryType.ActiveDirectory)]
internal sealed class DirectoryAccountsLiveTests(DirectoryType type) : IAsyncDisposable
{
    private readonly DirectoryTestApp _test = new();
    private TestDirectory _directory = null!;

    [OneTimeSetUp]
    public static void NeedServers() => LiveTests.NeedServers();

    [SetUp]
    public void Start() => _directory = new TestDirectory(type);

    public async ValueTask DisposeAsync()
    {
        _directory?.Dispose();
        await _test.DisposeAsync();
    }

    [Test]
    public async Task Somebody_signs_in_gets_other_permissions_and_is_disabled()
    {
        var name = TestDirectory.NewName();
        var person = _directory.AddPerson(name, null, ("mail", "ada@example.com"));
        var group = _directory.AddGroup(person);
        var settings = _directory.Settings();
        settings.PermissionGroups["SuperAdmin"] = [group];
        await using var app = await _test.StartAsync(directory: settings);
        var (cookie, user) = await DirectoryTestApp.EnterAsync(app, name, TestDirectory.Password);
        Assert.That(user.ToJsonString(), Does.Contain($"\"userName\":\"{name}\"").And.Contain("\"email\":\"ada@example.com\",\"emailConfirmed\":true").And.Contain("\"SuperAdmin\"]"));

        // Not the last administrator, who would stay one.
        await _test.Database.AddAccountAsync("eve", "SuperAdmin");
        _directory.Delete(group);
        _test.Clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.Forbidden));

        _directory.Disable(person);
        _test.Clock.Ahead = TimeSpan.FromMinutes(32);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
        using var refused = await DirectoryTestApp.SignInAsync(app, name, TestDirectory.Password);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self +SuperAdmin", "PermissionsChanged nobody -SuperAdmin by Directory"]));
    }

    [Test]
    public async Task Wrong_passwords_are_told_for_the_account_of_the_person()
    {
        var name = TestDirectory.NewName();
        _directory.AddPerson(name);
        await using var app = await _test.StartAsync(directory: _directory.Settings());
        await DirectoryTestApp.EnterAsync(app, name, TestDirectory.Password);
        for (var i = 0; i < 4; i++)
        {
            using var refused = await DirectoryTestApp.SignInAsync(app, name, "wrong");
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self", "SignInBlocked nobody"]));
    }

    [Test]
    public async Task An_administrator_who_has_left_stops_the_start_only_when_nobody_could_become_one()
    {
        var name = TestDirectory.NewName();
        _directory.AddPerson(name);
        var directoryOnly = new Dictionary<string, string?> { ["Local:Enabled"] = "false" };
        var settings = _directory.Settings();
        settings.AdminUsers = ["nobody", "*"];
        var problem = await Assert.CatchAsync(() => _test.StartAsync(directoryOnly, done: false, directory: settings));
        Assert.That(problem, Is.InstanceOf<OptionsValidationException>());
        Assert.That(problem!.Message, Does.Contain("LoginSettings:Directory:AdminUsers").And.Contain("'nobody'").And.Contain("'*'"));

        // Whoever comes from a provider does not become one, because the settings name somebody else.
        await Assert.CatchAsync<OptionsValidationException>(() => _test.StartAsync(new()
        {
            ["Local:Enabled"] = "false",
            ["OAuthSettings:Google:Enabled"] = "true",
            ["OAuthSettings:Google:AppId"] = "id",
            ["OAuthSettings:Google:AppSecret"] = "hidden",
            ["HttpSettings:PublicUrl"] = "https://app.example.com"
        }, done: false, directory: settings));

        // The form on the sign-in page can make the first one.
        await using (await _test.StartAsync(done: false, directory: settings))
            assertWarnings(1);
        settings.AdminUsers = ["nobody", "*", name];
        await using (await _test.StartAsync(directoryOnly, done: false, directory: settings))
            assertWarnings(2);
        settings.AdminUsers = ["nobody", "*"];
        await _test.Database.AddAsync(new AccountState { Name = AccountState.SetupDone });
        await using (await _test.StartAsync(directoryOnly, directory: settings))
            assertWarnings(3);

        void assertWarnings(int starts)
        {
            foreach (var unknown in new[] { "nobody", "*" })
                Assert.That(_test.Log.Text.Split($"exactly one person in the directory: '{unknown}'. Remove it"), Has.Length.EqualTo(starts + 1));
        }
    }

    [Test]
    public async Task The_directory_says_whether_it_may_have_the_password([Values(0, 1)] int answered)
    {
        var name = TestDirectory.NewName();
        _directory.AddPerson(name);
        var settings = _directory.Settings();
        // The first connection looks the person up, and the second one has the password.
        await using var proxy = new HangingProxy(settings.Port!.Value, answered);
        settings.Port = proxy.Port;
        settings.Timeout = TimeSpan.FromSeconds(4);
        await using var services = TestDirectory.Start(settings, _test.Log);
        var result = await services.GetRequiredService<IDirectoryService>().SignInAsync(name, TestDirectory.Password);
        Assert.That((result.Answer, result.MayHavePassword), Is.EqualTo((DirectoryAnswer.NoAnswer, answered == 1)), _test.Log.Text);
    }

    /// <summary>Passes the first connections on to the directory, and says nothing on the others.</summary>
    private sealed class HangingProxy : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<TcpClient> _clients = [];
        private readonly Task _accepting;

        public HangingProxy(int directoryPort, int answered)
        {
            _listener.Start();
            _accepting = acceptAsync(directoryPort, answered);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public async ValueTask DisposeAsync()
        {
            _listener.Stop();
            await _accepting;
            _clients.ForEach(c => c.Dispose());
        }

        private async Task acceptAsync(int directoryPort, int answered)
        {
            try
            {
                for (var i = 0; ; i++)
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    _clients.Add(client);
                    if (i >= answered)
                        continue;
                    var directory = new TcpClient();
                    _clients.Add(directory);
                    await directory.ConnectAsync(IPAddress.Loopback, directoryPort);
                    _ = passAsync(client, directory);
                    _ = passAsync(directory, client);
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                // The listener has stopped.
            }
        }

        private static async Task passAsync(TcpClient from, TcpClient to)
        {
            try
            {
                await from.GetStream().CopyToAsync(to.GetStream());
                to.Client.Shutdown(SocketShutdown.Send);
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
            {
                // One side is gone.
            }
        }
    }
}
