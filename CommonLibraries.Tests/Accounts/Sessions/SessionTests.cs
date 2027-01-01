using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Models.Sessions;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Sessions;

public class SessionTests
{
    // Short, so another server notices soon; long, so a server that remembers a session is noticed too.
    private static readonly Dictionary<string, string?> quick = new() { ["SessionCheckInterval"] = "00:00:01" };
    private static readonly Dictionary<string, string?> slow = new() { ["SessionCheckInterval"] = "01:00:00" };

    private AccountsDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AccountsDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task The_signed_in_user_is_known_with_name_and_permissions()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        var ada = await _database.AddAccountAsync("Ada", "StockReader");
        var cookie = await app.SignInAsync(ada.Id);
        var me = JsonNode.Parse(await (await app.SendAsync(HttpMethod.Get, "api/account/me", cookie)).Content.ReadAsStringAsync())!;
        Assert.That(me.ToJsonString(), Is.EqualTo(
            $$"""{"id":"{{ada.Id}}","userName":"Ada","displayName":"Ada","email":null,"emailConfirmed":false,"permissions":["Public","StockReader"],"profileComplete":true}"""));
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task The_database_has_only_the_hash_of_the_secret()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        await app.SignInAsync((await _database.AddAccountAsync()).Id);
        await using var db = _database.Open();
        // Hex, because some databases take capital and small letters for the same.
        Assert.That((await db.AccountSessions.SingleAsync()).SecretHash, Does.Match("^[0-9a-f]{64}$"));
    }

    [TestCase("http://localhost", null, AccountsTestApp.Cookie, false)]
    [TestCase("https://localhost", null, "__Host-" + AccountsTestApp.Cookie, true)]
    [TestCase("https://localhost/base", null, "__Host-" + AccountsTestApp.Cookie, true, Description = "browsers refuse this name with another path")]
    [TestCase("http://localhost", "https://shop.example.com", "__Host-" + AccountsTestApp.Cookie, true)]
    public async Task The_cookie_is_as_safe_as_the_address_allows(string address, string? publicUrl, string name, bool secure)
    {
        await using var app = await AccountsTestApp.StartAsync(_database, new() { ["HttpSettings:PublicUrl"] = publicUrl });
        using var client = app.GetTestClient();
        var response = await client.PostAsync($"{address}/test/sign-in/{(await _database.AddAccountAsync()).Id}", null);
        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        Assert.That(cookie, Does.StartWith(name + "=").And.Contain("path=/;").And.Contain("samesite=lax").And.Contain("httponly").And.Contain("expires="));
        Assert.That(cookie.Contains("secure"), Is.EqualTo(secure));
        Assert.That(cookie, Does.Not.Contain("domain"));
    }

    [TestCase("http://localhost", true, "Origin=https://localhost")]
    [TestCase("http://localhost", true, "Origin=https://shop.example.com", "Sec-Fetch-Site=same-origin", Description = "the proxy changes the host")]
    [TestCase("http://localhost", true, "X-Forwarded-Proto=https")]
    [TestCase("http://localhost", true, "Forwarded=for=192.0.2.1;proto=https")]
    [TestCase("http://localhost", false, "Origin=http://localhost", "Sec-Fetch-Site=same-origin")]
    [TestCase("https://localhost", false, "Origin=https://localhost")]
    public async Task A_cookie_that_is_less_safe_than_the_address_of_the_browser_is_reported_once(string address, bool isReported, params string[] headers)
    {
        using var log = new TestLog();
        await using var app = await AccountsTestApp.StartAsync(_database, log: log);
        using var client = app.GetTestClient();
        foreach (var header in headers.Select(h => h.Split('=', 2)))
            client.DefaultRequestHeaders.Add(header[0], header[1]);
        var ada = await _database.AddAccountAsync();
        for (var i = 0; i < 2; i++)
            using (var response = await client.PostAsync($"{address}/test/sign-in/{ada.Id}", null))
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(log.Text.Split("Warning: The session cookie is not marked as Secure"), Has.Length.EqualTo(isReported ? 2 : 1), log.Text);
    }

    [Test]
    public async Task A_sign_in_never_continues_the_session_of_the_browser([Values] bool sameUser)
    {
        await using var app = await AccountsTestApp.StartAsync(_database, slow);
        var (ada, ben) = (await _database.AddAccountAsync("ada"), await _database.AddAccountAsync("ben"));
        // Somebody may have planted this cookie, and would be signed in as the next user of the browser.
        var planted = await app.SignInAsync(ben.Id);
        Assert.That(await app.StatusOfAsync("test/member", planted), Is.EqualTo(HttpStatusCode.OK));
        var cookie = await app.SignInAsync(sameUser ? ben.Id : ada.Id, planted);
        Assert.That(await app.StatusOfAsync("test/member", planted), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await nameOf(app, cookie), Is.EqualTo(sameUser ? "ben" : "ada"));
    }

    [Test]
    public async Task A_cookie_of_one_server_works_on_the_other_and_so_does_the_end()
    {
        var folders = new[] { Directory.CreateTempSubdirectory(), Directory.CreateTempSubdirectory() };
        await using var first = await AccountsTestApp.StartAsync(_database, quick, contentRoot: folders[0].FullName);
        await using var second = await AccountsTestApp.StartAsync(_database, quick, contentRoot: folders[1].FullName);
        var cookie = await first.SignInAsync((await _database.AddAccountAsync()).Id);
        Assert.That(await second.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        using var logout = await second.SendAsync(HttpMethod.Post, "api/account/logout", cookie);
        Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(logout.Headers.GetValues("Set-Cookie").Single(), Does.StartWith(AccountsTestApp.Cookie + "=;").And.Contain("01 Jan 1970"));
        Assert.That(await second.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized), "at once here");
        Assert.That(() => first.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized).After(5000, 50));
        foreach (var folder in folders)
            folder.Delete(true);
    }

    [Test]
    public async Task A_check_is_remembered_for_the_interval()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, slow);
        var ada = await _database.AddAccountAsync();
        var cookie = await app.SignInAsync(ada.Id);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        await db.AccountSessions.ExecuteDeleteAsync();
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Disabled_accounts_and_old_sessions_are_not_signed_in([Values] bool disabled)
    {
        await using var app = await AccountsTestApp.StartAsync(_database, quick);
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        if (disabled)
            await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, true));
        else
            await db.AccountSessions.ExecuteUpdateAsync(set => set.SetProperty(s => s.Ends, DateTime.UtcNow.AddSeconds(-1)));
        Assert.That(() => app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized).After(5000, 50));
    }

    [Test]
    public async Task A_session_in_use_does_not_end()
    {
        // The check is remembered for longer than a session lasts without use.
        var clock = new TestClock();
        await using var app = await AccountsTestApp.StartAsync(_database, new() { ["SessionCheckInterval"] = "01:00:00", ["SessionDuration"] = "00:40:00" },
            builder: b => b.Services.AddSingleton<TimeProvider>(clock));
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        for (; clock.Ahead < TimeSpan.FromMinutes(90); clock.Ahead += TimeSpan.FromMinutes(15))
            Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        clock.Ahead += TimeSpan.FromMinutes(41);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task A_session_with_a_limit_ends_also_in_use()
    {
        var clock = new TestClock();
        await using var app = await AccountsTestApp.StartAsync(_database, quick, builder: b => b.Services.AddSingleton<TimeProvider>(clock));
        using var signIn = await app.SendAsync(HttpMethod.Post, $"test/sign-in/{(await _database.AddAccountAsync()).Id}?limit=12:00:00");
        var cookie = signIn.Headers.GetValues("Set-Cookie").Single();
        await using var db = _database.Open();
        var before = await db.AccountSessions.AsNoTracking().SingleAsync();
        Assert.That(before.Ends, Is.EqualTo(before.Created.AddHours(12)).Within(5).Seconds);
        Assert.That(DateTime.Parse(cookie.Split("expires=")[1].Split(';')[0], CultureInfo.InvariantCulture).ToUniversalTime(), Is.EqualTo(before.Ends).Within(1).Seconds);

        await db.AccountSessions.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastSeen, before.LastSeen.AddMinutes(-6)));
        Assert.That(await app.StatusOfAsync("test/member", cookie.Split(';')[0]), Is.EqualTo(HttpStatusCode.OK));
        var after = await db.AccountSessions.AsNoTracking().SingleAsync();
        Assert.That(after.LastSeen, Is.GreaterThanOrEqualTo(before.LastSeen));
        Assert.That(after.Ends, Is.EqualTo(before.Ends));
        clock.Ahead = TimeSpan.FromHours(12);
        Assert.That(await app.StatusOfAsync("test/member", cookie.Split(';')[0]), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Users_see_and_end_their_own_sessions_only()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, slow);
        var (ada, ben) = (await _database.AddAccountAsync("ada"), await _database.AddAccountAsync("ben"));
        var (here, there, other) = (await app.SignInAsync(ada.Id), await app.SignInAsync(ada.Id), await app.SignInAsync(ben.Id));
        var (mine, bens) = (await sessionsOf(app, here), await sessionsOf(app, other));
        Assert.That(mine.Select(s => (bool)s!["current"]!), Is.EquivalentTo([true, false]));

        using var refused = await app.SendAsync(HttpMethod.Delete, $"api/account/sessions/{bens[0]!["id"]}", here);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await app.StatusOfAsync("test/member", other), Is.EqualTo(HttpStatusCode.OK));

        Assert.That(await app.StatusOfAsync("test/member", there), Is.EqualTo(HttpStatusCode.OK));
        using var ended = await app.SendAsync(HttpMethod.Delete, $"api/account/sessions/{mine.Single(s => !(bool)s!["current"]!)!["id"]}", here);
        Assert.That(ended.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await app.StatusOfAsync("test/member", there), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await app.StatusOfAsync("test/member", here), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task The_list_names_the_device_and_the_database_has_nothing_else_of_the_header()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Mobile/15E148 Safari/604.1");
        using var signIn = await client.PostAsync($"test/sign-in/{(await _database.AddAccountAsync()).Id}", null);
        var sessions = await sessionsOf(app, signIn.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        Assert.That((string?)sessions.Single()!["device"], Is.EqualTo("Safari on iPhone"));
        await using var db = _database.Open();
        Assert.That((await db.AccountSessions.SingleAsync()).Device, Is.EqualTo("Safari on iPhone"));
    }

    [Test]
    public async Task All_sessions_can_end_at_once([Values] bool fromCode)
    {
        await using var app = await AccountsTestApp.StartAsync(_database, slow);
        var (ada, ben) = (await _database.AddAccountAsync("ada"), await _database.AddAccountAsync("ben"));
        var cookies = new[] { await app.SignInAsync(ada.Id), await app.SignInAsync(ada.Id) };
        var other = await app.SignInAsync(ben.Id);
        foreach (var cookie in cookies)
            Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        if (fromCode)
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IAccountService>().EndAllSessionsAsync(ada.Id);
        }
        else
            (await app.SendAsync(HttpMethod.Delete, "api/account/sessions", cookies[0])).Dispose();
        foreach (var cookie in cookies)
            Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await app.StatusOfAsync("test/member", other), Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("test/member", null, 401, "General")]
    [TestCase("hubs/test/negotiate", null, 401, "General")]
    [TestCase("api/account/me", null, 401, "General")]
    [TestCase("test/admin", "StockReader", 403, "InvalidInput")]
    public async Task Without_permission_there_is_an_error_and_no_redirect(string path, string? permission, int status, string code)
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        var cookie = permission == null ? null : await app.SignInAsync((await _database.AddAccountAsync("ada", permission)).Id);
        using var response = await app.SendAsync(path.Contains("negotiate") ? HttpMethod.Post : HttpMethod.Get, path, cookie);
        using var application = await app.SendAsync(HttpMethod.Get, "account-errors/application");
        Assert.That((int)response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType, Is.EqualTo(application.Content.Headers.ContentType));
        Assert.That(await AccountsTestApp.ErrorOfAsync(response), Does.Contain($"\"error\":\"{code}\""));
    }

    [Test]
    public async Task Users_without_a_complete_profile_reach_only_what_allows_them()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, slow, accounts: a => a.UseProfile<NewMember, MemberProfile>());
        var ada = await _database.AddAccountAsync();
        var cookie = await app.SignInAsync(ada.Id);
        using var refused = await app.SendAsync(HttpMethod.Get, "test/member", cookie);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await AccountsTestApp.ErrorOfAsync(refused), Does.Contain("The profile is not complete"));
        Assert.That(await app.StatusOfAsync("test/profile", cookie), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await app.StatusOfAsync("test/public", cookie), Is.EqualTo(HttpStatusCode.OK), "open to everybody");
        Assert.That(await app.StatusOfAsync("test/member"), Is.EqualTo(HttpStatusCode.Unauthorized));
        using var me = await app.SendAsync(HttpMethod.Get, "api/account/me", cookie);
        Assert.That(await me.Content.ReadAsStringAsync(), Does.Contain("\"profileComplete\":false"));

        Assert.That(await ownCheckOf(app, cookie), Is.EqualTo("false"), "when the application asks itself");

        await _database.AddAsync(new Member { AccountId = ada.Id, City = "Pécs" });
        Assert.That(await ownCheckOf(app, cookie), Is.EqualTo("true"));
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_filter_for_all_controllers_refuses_incomplete_profiles_too()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, accounts: a => a.UseProfile<NewMember, MemberProfile>(),
            builder: b => b.Services.Configure<MvcOptions>(mvc => mvc.Filters.Add(new AuthorizeFilter())));
        var ada = await _database.AddAccountAsync();
        var cookie = await app.SignInAsync(ada.Id);
        using var refused = await app.SendAsync(HttpMethod.Get, "guest-basket", cookie);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await AccountsTestApp.ErrorOfAsync(refused), Does.Contain("The profile is not complete"));
        Assert.That(await app.StatusOfAsync("api/account/me", cookie), Is.EqualTo(HttpStatusCode.OK), "allows it");
        await _database.AddAsync(new Member { AccountId = ada.Id });
        Assert.That(await app.StatusOfAsync("guest-basket", cookie), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Keys_can_be_encrypted_with_a_certificate()
    {
        var folder = Directory.CreateTempSubdirectory();
        var file = Path.Combine(folder.FullName, "keys.pfx");
        await File.WriteAllBytesAsync(file, NewCertificate());
        var settings = new Dictionary<string, string?> { ["KeyCertificate:Path"] = file, ["KeyCertificate:Password"] = "test" };
        await using var first = await AccountsTestApp.StartAsync(_database, settings);
        await using var second = await AccountsTestApp.StartAsync(_database, settings);
        await using var db = _database.Open();
        Assert.That((await db.AccountProtectionKeys.SingleAsync()).Xml, Does.Contain("EncryptedData").And.Not.Contain("masterKey"));
        var cookie = await first.SignInAsync((await _database.AddAccountAsync()).Id);
        Assert.That(await second.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));

        settings["KeyCertificate:Password"] = "hidden";
        var problem = await Assert.CatchAsync<InvalidOperationException>(() => AccountsTestApp.StartAsync(_database, settings));
        Assert.That(problem!.Message, Does.Contain("LoginSettings:KeyCertificate").And.Not.Contain("hidden"));
        folder.Delete(true);
    }

    [Test]
    public async Task A_certificate_that_does_not_fit_the_keys_stops_the_start([Values] bool another)
    {
        var folder = Directory.CreateTempSubdirectory();
        await (await AccountsTestApp.StartAsync(_database, withCertificate("first"))).DisposeAsync();
        var settings = another ? withCertificate("second") : [];
        var problem = await Assert.CatchAsync<InvalidOperationException>(() => AccountsTestApp.StartAsync(_database, settings));
        Assert.That(problem!.Message, Does.Contain("LoginSettings:KeyCertificate").And.Contain("AccountProtectionKeys"));
        // A key that has expired protects nothing any more.
        await using (var later = await AccountsTestApp.StartAsync(_database, settings,
            builder: b => b.Services.AddSingleton<TimeProvider>(new TestClock { Ahead = TimeSpan.FromDays(91) })))
            Assert.That(await later.StatusOfAsync("test/public"), Is.EqualTo(HttpStatusCode.OK));
        // What the message advises.
        await using (var db = _database.Open())
            await db.AccountProtectionKeys.ExecuteDeleteAsync();
        await using var app = await AccountsTestApp.StartAsync(_database, settings);
        Assert.That(await app.StatusOfAsync("test/member", await app.SignInAsync((await _database.AddAccountAsync()).Id)), Is.EqualTo(HttpStatusCode.OK));
        folder.Delete(true);

        Dictionary<string, string?> withCertificate(string name)
        {
            var file = Path.Combine(folder.FullName, name + ".pfx");
            File.WriteAllBytes(file, NewCertificate());
            return new() { ["KeyCertificate:Path"] = file, ["KeyCertificate:Password"] = "test" };
        }
    }

    [Test]
    public async Task What_was_remembered_counts_no_more_once_the_session_was_missing()
    {
        var clock = new TestClock();
        await using var app = await AccountsTestApp.StartAsync(_database, slow, builder: b => b.Services.AddSingleton<TimeProvider>(clock));
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        await db.AccountSessions.ExecuteDeleteAsync();
        // Late enough to write the use into the database, which finds that there is no session.
        clock.Ahead = TimeSpan.FromMinutes(6);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
        // No use of the session, so the server would not ask the database.
        using var hub = await app.SendAsync(HttpMethod.Post, "hubs/test/negotiate", cookie);
        Assert.That(hub.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task An_account_that_was_deleted_elsewhere_is_not_signed_in()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, slow);
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        Assert.That(await app.StatusOfAsync("api/account/me", cookie), Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        await db.Accounts.ExecuteDeleteAsync();
        Assert.That(await app.StatusOfAsync("api/account/me", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Old_rows_are_deleted_without_any_setting()
    {
        await _database.MigrateAsync();
        var ada = await _database.AddAccountAsync();
        await _database.AddAsync(RowsToCleanUp(ada.Id));
        // InitializeHostedJobs is not called here.
        await using var app = await AccountsTestApp.StartAsync(_database);
        Assert.That(() => RowsLeftAsync(_database), Is.EqualTo("alive alive alive").After(5000, 50));
    }

    [Test]
    public async Task The_clean_up_can_be_switched_off()
    {
        await _database.MigrateAsync();
        await _database.AddAsync(RowsToCleanUp((await _database.AddAccountAsync()).Id));
        var before = await RowsLeftAsync(_database);
        using var log = new TestLog();
        await using var app = await AccountsTestApp.StartAsync(_database, new() { ["CleanUp:Enabled"] = "false" }, log: log);
        Assert.That(log.Text, Does.Contain("Initializing hosted job: Accounts clean-up").And.Not.Contain("'Accounts clean-up' starting"));
        Assert.That(await RowsLeftAsync(_database), Is.EqualTo(before));
    }

    /// <summary>A PKCS #12 file with the password "test".</summary>
    internal static byte[] NewCertificate()
    {
        using var rsa = RSA.Create(2048);
        using var certificate = new CertificateRequest("CN=keys", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return certificate.Export(X509ContentType.Pkcs12, "test");
    }

    internal static object[] RowsToCleanUp(Guid accountId)
    {
        var (now, past, future) = (DateTime.UtcNow, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddDays(1));
        return
        [
            session("alive", future), session("expired", past), session("revoked", future, past),
            new AccountToken { AccountId = accountId, Hash = "alive", Ends = future }, new AccountToken { AccountId = accountId, Hash = "expired", Ends = past },
            new AccountToken { AccountId = accountId, Hash = "used", Ends = future, Used = past },
            new AccountAttempt { ClientHash = "alive", At = now.AddMinutes(-14) }, new AccountAttempt { ClientHash = "old", At = now.AddMinutes(-16) }
        ];

        AccountSession session(string hash, DateTime ends, DateTime? revoked = null) =>
            new() { AccountId = accountId, SecretHash = hash, Created = past, LastSeen = past, Ends = ends, Revoked = revoked };
    }

    internal static async Task<string> RowsLeftAsync(AccountsDatabase database)
    {
        await using var db = database.Open();
        return string.Join(' ', [.. await db.AccountSessions.Select(s => s.SecretHash).ToArrayAsync(), .. await db.AccountTokens.Select(t => t.Hash).ToArrayAsync(),
            .. await db.AccountAttempts.Select(a => a.ClientHash!).ToArrayAsync()]);
    }

    private static async Task<string> ownCheckOf(WebApplication app, string cookie) =>
        await (await app.SendAsync(HttpMethod.Get, "test/own-check", cookie)).Content.ReadAsStringAsync();

    private static async Task<string> nameOf(WebApplication app, string cookie)
    {
        using var me = await app.SendAsync(HttpMethod.Get, "api/account/me", cookie);
        return (await me.Content.ReadFromJsonAsync<JsonObject>())!["userName"]!.GetValue<string>();
    }

    private static async Task<JsonArray> sessionsOf(WebApplication app, string cookie)
    {
        using var sessions = await app.SendAsync(HttpMethod.Get, "api/account/sessions", cookie);
        return (await sessions.Content.ReadFromJsonAsync<JsonArray>())!;
    }
}
