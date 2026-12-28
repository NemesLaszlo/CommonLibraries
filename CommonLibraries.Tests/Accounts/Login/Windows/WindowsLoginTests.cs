using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Tests.Accounts.Login.Directory;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Login.Windows;

/// <summary>
/// The login with a Windows account on each engine, with a stand-in for the server that checks the account. SQLite needs no server; the others
/// run with the live tests. Kerberos and a real domain need a server that is in one, so no test has them.
/// </summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class WindowsLoginTests(DatabaseEngine engine)
{
    private const string Path = "api/account/login/windows";
    private const string AdaSid = "S-1-5-21-1-2-3-1104";
    private const string Ada = @"Negotiate CORP\ada " + AdaSid;

    private DirectoryTestApp _test = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start()
    {
        _test = new DirectoryTestApp(engine);
        _test.Directory.Set("1", "ada", "ada@example.com", "Ada Lovelace", DirectoryTestApp.ReaderByGroup);
        _test.Directory.WindowsAccounts[AdaSid] = "1";
        _test.Directory.WindowsAccounts["ada@CORP.EXAMPLE.COM"] = "1";
    }

    [TearDown]
    public async Task Stop() => await _test.DisposeAsync();

    [Test]
    public async Task The_first_sign_in_creates_an_account_and_the_next_ones_find_it()
    {
        await using var app = await startAsync();
        var (address, cookie) = await openAsync(app, $"{Path}?returnUrl=/meetings?day=1", Ada);
        Assert.That(address, Is.EqualTo("http://localhost/meetings?day=1"));
        Assert.That(await app.StatusOfAsync("test/needs/StockReader", cookie), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self +StockReader"]));

        (address, _) = await openAsync(app, Path, Ada);
        Assert.That(address, Is.EqualTo("http://localhost/"));
        Assert.That(await _test.EventsAsync(), Has.Length.EqualTo(1));
        await using var db = _test.Database.Open();
        var account = await db.Accounts.SingleAsync();
        Assert.That((account.UserName, account.DisplayName, account.Source, account.PasswordHash),
            Is.EqualTo(("ada", "Ada Lovelace", AccountSource.Directory, (string?)null)));
        Assert.That((account.Email, account.ReservedEmailKey), Is.EqualTo(("ada@example.com", ComparisonForm.Of("ada@example.com"))));
        Assert.That(await db.AccountSessions.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task The_login_with_the_password_of_the_directory_opens_the_same_account()
    {
        await using var app = await startAsync(new() { ["Directory:Enabled"] = "true" });
        await DirectoryTestApp.EnterAsync(app, "ada");
        await openAsync(app, Path, Ada);
        // Without Windows, the ticket has the name and no identifier.
        await openAsync(app, Path, "Kerberos ada@CORP.EXAMPLE.COM");
        await using var db = _test.Database.Open();
        Assert.That(await db.Accounts.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.AccountSessions.CountAsync(), Is.EqualTo(3));
    }

    [Test]
    public async Task Without_its_event_the_new_account_is_taken_back()
    {
        await using var app = await startAsync();
        _test.Broken.Kind = AccountEventKind.Created;
        await refusedAsync(app, Ada, "failed");
        await using var db = _test.Database.Open();
        Assert.That(await db.Accounts.AnyAsync(), Is.False);
        Assert.That(_test.Log.Text, Does.Contain("Error: Somebody has a Windows account that was accepted, but could not be signed in"));

        _test.Broken.Kind = null;
        await openAsync(app, Path, Ada);
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self +StockReader"]));
    }

    [TestCase(@"Negotiate OTHER\ada S-1-5-21-7-8-9-1104", Description = "Another domain has the same user name")]
    [TestCase(@"Negotiate SERVER\ada S-1-5-21-4-5-6-1001", Description = "The server itself has the same user name")]
    [TestCase("Kerberos ada@OTHER.EXAMPLE.COM")]
    [TestCase(@"NTLM CORP\ada", Description = "Nobody says that this name is from the domain")]
    [TestCase("NTLM ada@CORP.EXAMPLE.COM")]
    public async Task An_account_that_the_domain_does_not_have_is_refused(string account)
    {
        await using var app = await startAsync();
        await openAsync(app, Path, Ada);
        await refusedAsync(app, account, "unknownWindowsAccount");
        await using var db = _test.Database.Open();
        Assert.That((await db.Accounts.CountAsync(), await db.AccountSessions.CountAsync()), Is.EqualTo((1, 1)));
        Assert.That(_test.Log.Text, Does.Contain("it is not from the domain of LoginSettings:Windows:Domain"));
    }

    [Test]
    public async Task Somebody_who_is_disabled_cannot_sign_in([Values] bool inDirectory)
    {
        await using var app = await startAsync();
        await openAsync(app, Path, Ada);
        await using var db = _test.Database.Open();
        if (inDirectory)
            _test.Directory.Disabled["1"] = true;
        else
            await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, true));
        await refusedAsync(app, Ada, "accountDisabled");
        Assert.That(await db.AccountSessions.CountAsync(), Is.EqualTo(1), "the one from before");
    }

    [Test]
    public async Task The_directory_ends_the_session_of_somebody_who_leaves()
    {
        await using var app = await startAsync();
        var (_, cookie) = await openAsync(app, Path, Ada);
        _test.Directory.Remove("1");
        _test.Clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task While_the_directory_is_away_nobody_signs_in()
    {
        await using var app = await startAsync();
        _test.Directory.Always = new DirectoryResult(DirectoryAnswer.NoAnswer);
        await refusedAsync(app, Ada, "unavailable");
    }

    [Test]
    public async Task While_the_setup_is_open_only_an_administrator_of_the_directory_gets_in()
    {
        await using var app = await startAsync(done: false);
        await refusedAsync(app, Ada, "setupNotDone");
        _test.Directory.Set("1", "ada", null, null, DirectoryTestApp.AdminByGroup);
        await openAsync(app, Path, Ada);
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["FirstAdministrator self +SuperAdmin"]));
    }

    [Test]
    public async Task A_browser_that_sends_nothing_is_asked_and_led_back()
    {
        await using var app = await startAsync();
        using var response = await sendAsync(app, $"{Path}?returnUrl=/a%22b%26c", null);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(response.Headers.WwwAuthenticate.ToString(), Is.EqualTo("Negotiate"));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        Assert.That(response.Content.Headers.ContentType?.ToString(), Is.EqualTo("text/html; charset=utf-8"));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(
            "content=\"0; url=http://localhost/sign-in?provider=windows&amp;error=canceled&amp;returnUrl=%2Fa%22b%26c\""));
    }

    [TestCase("//evil.example.com")]
    [TestCase("https://evil.example.com")]
    [TestCase(@"/\evil.example.com")]
    public async Task Nobody_is_led_to_another_site(string returnUrl)
    {
        await using var app = await startAsync();
        Assert.That((await openAsync(app, $"{Path}?returnUrl={Uri.EscapeDataString(returnUrl)}", Ada)).Address, Is.EqualTo("http://localhost/"));
    }

    [TestCase("X-Forwarded-For", "10.1.2.3")]
    [TestCase("Forwarded", "for=10.1.2.3")]
    [TestCase("Via", "1.1 proxy")]
    public async Task Behind_a_proxy_it_works_only_when_the_settings_say_so(string header, string value)
    {
        await using (var app = await startAsync())
        {
            await refusedAsync(app, Ada, "failed", (header, value));
            await refusedAsync(app, Ada, "failed", (header, value));
            Assert.That(_test.Log.Text.Split("LoginSettings:Windows:ProxyKeepsConnections"), Has.Length.EqualTo(2), "told once");
        }
        await using var allowed = await startAsync(new() { ["Windows:ProxyKeepsConnections"] = "true" });
        using var response = await sendAsync(allowed, Path, Ada, (header, value));
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("http://localhost/"));
    }

    [Test]
    public async Task Nothing_works_when_it_is_off()
    {
        await using var app = await startAsync(new() { ["Windows:Enabled"] = "false" });
        await refusedAsync(app, Ada, "notEnabled");
        Assert.That(await app.Services.GetRequiredService<IAuthenticationSchemeProvider>().GetSchemeAsync("windows-login"), Is.Null);
        Assert.That(await methodsAsync(app), Is.False);
    }

    [Test]
    public async Task Only_the_session_says_who_is_signed_in([Values] bool isOn)
    {
        await using var app = await startAsync(new() { ["Windows:Enabled"] = isOn ? "true" : "false" });
        // IIS names the user of each request, also of one whom the application does not know.
        foreach (var account in new[] { Ada, @"Negotiate OTHER\eve S-1-5-21-7-8-9-1200" })
        {
            using var response = await sendAsync(app, "test/member", account);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }
        Assert.That((await app.Services.GetRequiredService<IAuthenticationSchemeProvider>().GetDefaultAuthenticateSchemeAsync())!.Name,
            Is.Not.EqualTo("windows-login"));
        Assert.That(await methodsAsync(app), Is.EqualTo(isOn));
    }

    [Test]
    public async Task A_server_with_its_own_check_that_is_off_stops_the_start()
    {
        var problem = await Assert.CatchAsync<OptionsValidationException>(() => startAsync(isServerOn: false));
        Assert.That(problem!.Message, Does.Contain("Anonymous Authentication to Enabled"));
        await using var app = await startAsync(new() { ["Windows:Enabled"] = "false" }, isServerOn: false);
        Assert.That(await app.StatusOfAsync("test/public"), Is.EqualTo(HttpStatusCode.OK));
    }

    private Task<WebApplication> startAsync(Dictionary<string, string?>? settings = null, bool done = true, bool isServerOn = true)
    {
        var values = new Dictionary<string, string?>
        {
            // The people come from there, and nobody signs in with a password.
            ["Directory:Enabled"] = "false",
            ["Directory:LdapRoot"] = "OU=Staff,DC=corp,DC=example,DC=com",
            ["Windows:Enabled"] = "true",
            ["Windows:Domain"] = "corp.example.com"
        };
        foreach (var (name, value) in settings ?? [])
            values[name] = value;
        return _test.StartAsync(values, done, more: services => StandInWindowsServer.AddTo(services, isServerOn));
    }

    /// <summary>Signs in, and returns where the browser goes, with the session cookie.</summary>
    private static async Task<(string Address, string Cookie)> openAsync(WebApplication app, string path, string account)
    {
        using var response = await sendAsync(app, path, account);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());
        Assert.That(AccountsTestApp.CookieOf(response), Is.Not.Null, response.Headers.Location?.ToString());
        return (response.Headers.Location!.ToString(), AccountsTestApp.CookieOf(response)!);
    }

    private static async Task refusedAsync(WebApplication app, string account, string error, (string Name, string Value)? header = null)
    {
        using var response = await sendAsync(app, $"{Path}?returnUrl=/meetings", account, header);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"http://localhost/sign-in?provider=windows&error={error}&returnUrl=%2Fmeetings"));
        Assert.That(AccountsTestApp.CookieOf(response), Is.Null);
    }

    private static async Task<HttpResponseMessage> sendAsync(WebApplication app, string path, string? account, (string Name, string Value)? header = null)
    {
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (account != null)
            request.Headers.Add(StandInWindowsServer.Header, account);
        if (header is var (name, value))
            request.Headers.Add(name, value);
        return await client.SendAsync(request);
    }

    private static async Task<bool> methodsAsync(WebApplication app)
    {
        using var client = app.GetTestClient();
        return (await client.GetFromJsonAsync<JsonObject>("api/account/methods"))!["windows"]!.GetValue<bool>();
    }
}
