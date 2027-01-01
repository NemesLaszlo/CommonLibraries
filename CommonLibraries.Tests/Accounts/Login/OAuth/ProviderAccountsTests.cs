using System.Net;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Tests.Accounts.Login.Directory;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>
/// The accounts of people who come from a provider, and how they link logins, on each engine. SQLite needs no server; the others run
/// with the live tests.
/// </summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class ProviderAccountsTests(DatabaseEngine engine)
{
    private const string OnlyProviders = ";Local:Enabled=false";
    // Nobody listens there, and the test answers in its place.
    private const string WithDirectory = "Directory:Enabled=true;Directory:Host=127.0.0.1;Directory:Port=1;Directory:LdapRoot=DC=example;" +
        "Directory:User=reader;Directory:Password=hidden";

    private const string Password = "correct horse";

    private AccountsDatabase _database = null!;
    private BeforeTransaction _race = null!;
    private BrokenAudit _broken = null!;
    private StandInDirectory _directory = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => (_database, _race, _broken, _directory) =
        (new AccountsDatabase(engine), new BeforeTransaction(), new BrokenAudit(), new StandInDirectory());

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task The_first_sign_in_creates_an_account_and_the_next_one_finds_it()
    {
        await using var app = await startAsync();
        using var ada = app.OpenBrowser("ada-1", "ada@gmail.com", "Ada Lovelace");
        Assert.That(await ada.SignInAsync(), Is.EqualTo("/members"));
        var user = await ada.UserAsync();
        Assert.That(user, Does.Contain("\"userName\":\"ada\",\"displayName\":\"Ada Lovelace\",\"email\":\"ada@gmail.com\",\"emailConfirmed\":true,\"permissions\":[\"Public\"]"));

        // The same person, with another name and address by now.
        using var later = app.OpenBrowser("ada-1", "king@gmail.com", "Ada King");
        await later.SignInAsync();
        Assert.That(await later.UserAsync(), Is.EqualTo(user));
        Assert.That(await eventsAsync(), Is.EqualTo(["Created self"]));

        // However much it is used, the session ends after the time for logins at providers.
        app.Clock.Ahead = TimeSpan.FromHours(7);
        Assert.That(await later.StatusOfAsync("test/member"), Is.EqualTo(HttpStatusCode.OK));
        app.Clock.Ahead = TimeSpan.FromHours(13);
        Assert.That(await later.StatusOfAsync("test/member"), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase(false, true)]
    [TestCase(true, true)]
    [TestCase(true, false)]
    public async Task Two_first_sign_ins_of_one_person_at_once_give_one_account(bool isFirstEver, bool allowsNewUsers)
    {
        await using var first = await startAsync(OnlyProviders, allowsNewUsers, done: !isFirstEver, race: true);
        await using var second = await startAsync(OnlyProviders, allowsNewUsers, done: !isFirstEver);
        using var ada = first.OpenBrowser("ada-1");
        using var again = second.OpenBrowser("ada-1");
        _race.Action = async () => Assert.That(await again.SignInAsync(), Is.EqualTo("/members"));
        Assert.That(await ada.SignInAsync(), Is.EqualTo("/members"));
        Assert.That(await ada.UserAsync(), Is.EqualTo(await again.UserAsync()));
        Assert.That(await eventsAsync(), Is.EqualTo([isFirstEver ? "FirstAdministrator self +SuperAdmin" : "Created self"]));
    }

    [Test]
    public async Task Of_two_people_at_once_in_an_empty_application_one_is_the_administrator([Values] bool allowsNewUsers)
    {
        await using var first = await startAsync(OnlyProviders, allowsNewUsers, done: false, race: true);
        await using var second = await startAsync(OnlyProviders, allowsNewUsers, done: false);
        using var ada = first.OpenBrowser("ada-1", "ada@gmail.com");
        using var ben = second.OpenBrowser("ben-1", "ben@gmail.com");
        _race.Action = async () => Assert.That(await ben.SignInAsync(), Is.EqualTo("/members"));
        Assert.That(await ada.SignInAsync(), Is.EqualTo(allowsNewUsers ? "/members" : failed("newUsersNotAllowed")));
        Assert.That(await ben.StatusOfAsync("test/admin"), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await eventsAsync(), Is.EqualTo(allowsNewUsers
            ? new[] { "Created self", "FirstAdministrator self +SuperAdmin" }
            : ["FirstAdministrator self +SuperAdmin"]));
    }

    [Test]
    public async Task With_local_accounts_the_setup_comes_first()
    {
        await using var app = await startAsync(done: false);
        using var ada = app.OpenBrowser("ada-1");
        Assert.That(await ada.SignInAsync(), Is.EqualTo(failed("setupNotDone")));
        Assert.That(app.Log.Text, Does.Contain("there is no administrator yet"));
        Assert.That(await namesAsync(), Is.Empty);
    }

    [TestCase("AdminUsers:0=ben", false)]
    [TestCase("PermissionGroups:SuperAdmin:0=CN=Admins,DC=example", false)]
    [TestCase("AdminUsers:0=", true, Description = "names nobody")]
    public async Task Administrators_of_the_directory_come_before_the_first_person_of_a_provider(string setting, bool isAllowed)
    {
        await using var app = await startAsync($"{OnlyProviders};{WithDirectory};Directory:{setting}", allowsNewUsers: false, done: false);
        using var eve = app.OpenBrowser("eve-1");
        Assert.That(await eve.SignInAsync(), Is.EqualTo(isAllowed ? "/members" : failed("setupNotDone")));
        Assert.That(await eventsAsync(), Is.EqualTo(isAllowed ? ["FirstAdministrator self +SuperAdmin"] : Array.Empty<string>()));
    }

    [Test]
    public async Task Without_new_users_only_people_with_an_account_get_in()
    {
        await using var app = await startAsync(allowsNewUsers: false);
        using var ada = app.OpenBrowser("ada-1");
        Assert.That(await ada.SignInAsync(), Is.EqualTo(failed("newUsersNotAllowed")));
        Assert.That(app.Log.Text, Does.Contain("LoginSettings:OAuthSettings:Google:AllowNewUsers is false"));
        await linkAsync(await addAsync("ada"), "ada-1");
        Assert.That(await ada.SignInAsync(), Is.EqualTo("/members"));
    }

    [Test]
    public async Task Somebody_who_is_disabled_cannot_sign_in()
    {
        await using var app = await startAsync();
        var ada = AccountsDatabase.NewAccount("ada");
        ada.Disabled = true;
        await _database.AddAsync(ada);
        await linkAsync(ada, "ada-1");
        using var browser = app.OpenBrowser("ada-1");
        Assert.That(await browser.SignInAsync(), Is.EqualTo(failed("accountDisabled")));
        Assert.That(await browser.StatusOfAsync("test/member"), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase(true, "accountDisabled")]
    [TestCase(false, "newUsersNotAllowed")]
    public async Task What_changes_while_somebody_signs_in_counts(bool isDisabled, string error)
    {
        await using var app = await startAsync(allowsNewUsers: false, race: true);
        await linkAsync(await addAsync("ada"), "ada-1");
        await using var db = _database.Open();
        _race.Action = () => isDisabled
            ? db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, true))
            : db.AccountLogins.ExecuteDeleteAsync();
        using var browser = app.OpenBrowser("ada-1");
        Assert.That(await browser.SignInAsync(), Is.EqualTo(failed(error)));
        Assert.That(await db.AccountSessions.AnyAsync(), Is.False);
    }

    [Test]
    public async Task A_sign_in_waits_for_a_request_that_takes_the_login_away()
    {
        if (engine == DatabaseEngine.Sqlite)
            Assert.Ignore("SQLite lets nobody else in while somebody writes.");
        await using var app = await startAsync(allowsNewUsers: false);
        var ada = await addAsync("ada");
        await linkAsync(ada, "ada-1");
        await using var db = _database.Open();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockAccountAsync(ada.Id, default);
        using var browser = app.OpenBrowser("ada-1");
        var page = browser.SignInAsync();
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.That(page.IsCompleted, Is.False);
        await db.AccountLogins.ExecuteDeleteAsync();
        await transaction.CommitAsync();
        Assert.That(await page, Is.EqualTo(failed("newUsersNotAllowed")));
        Assert.That(await db.AccountSessions.AnyAsync(), Is.False);
    }

    [Test]
    public async Task Somebody_whom_the_directory_has_disabled_cannot_come_in_with_a_linked_login()
    {
        await using var app = await startAsync($";{WithDirectory}");
        _directory.Set("1", "ada");
        await DirectoryTestApp.EnterAsync(app.App, "ada");
        await using (var db = _database.Open())
            await linkAsync(await db.Accounts.AsNoTracking().SingleAsync(), "ada-1");
        using var browser = app.OpenBrowser("ada-1");
        Assert.That(await browser.SignInAsync(), Is.EqualTo("/members"));
        _directory.Disabled["1"] = true;
        app.Clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await browser.SignInAsync(), Is.EqualTo(failed("accountDisabled")));
    }

    [Test]
    public async Task An_address_of_another_account_does_not_open_that_account([Values] bool isAtOnce)
    {
        await using var app = await startAsync(race: true);
        var owner = AccountsDatabase.NewAccount("ada", ComparisonForm.Of("ada@gmail.com"));
        owner.Email = "ada@gmail.com";
        await _database.AddAsync(owner);
        if (isAtOnce)
            _race.Action = () => confirmAsync(owner);
        else
            await confirmAsync(owner);
        using var browser = app.OpenBrowser("ada-1", "Ada@gmail.com");
        Assert.That(await browser.SignInAsync(), Is.EqualTo(failed("emailTaken")));
        // Signed in, but with an account of its own.
        Assert.That(await browser.UserAsync(), Does.Contain("\"userName\":\"Ada-2\"").And.Contain("\"email\":null"));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.Where(a => a.UserName == "ada").Select(a => a.Email).SingleAsync(), Is.EqualTo("ada@gmail.com"));
    }

    [Test]
    public async Task Whoever_has_proved_an_address_gets_it_from_those_who_only_typed_it()
    {
        await using var app = await startAsync();
        var typed = AccountsDatabase.NewAccount("eve", ComparisonForm.Of("ada@gmail.com"));
        typed.Email = "ada@gmail.com";
        await _database.AddAsync(typed);
        using var browser = app.OpenBrowser("ada-1", "ada@gmail.com");
        Assert.That(await browser.SignInAsync(), Is.EqualTo("/members"));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.OrderBy(a => a.UserName).Select(a => $"{a.UserName} {a.Email}").ToArrayAsync(), Is.EqualTo(["ada ada@gmail.com", "eve "]));
    }

    [Test]
    public async Task Nobody_learns_with_an_address_that_is_not_proved_whether_it_has_an_account()
    {
        await using var app = await startAsync();
        var key = ComparisonForm.Of("ada@example.com");
        await _database.AddAsync(AccountsDatabase.NewAccount("ada", key, key));
        // Google cannot vouch for this address.
        using var browser = app.OpenBrowser("eve-1", "ada@example.com");
        Assert.That(await browser.SignInAsync(), Is.EqualTo("/members"));
        Assert.That(await browser.UserAsync(), Does.Contain("\"email\":\"ada@example.com\",\"emailConfirmed\":false"));
    }

    [Test]
    public async Task A_linked_login_opens_the_account_until_it_is_removed()
    {
        await using var app = await startAsync(allowsNewUsers: false);
        await addAsync("ada");
        using var browser = app.OpenBrowser("ada-1", "somebody@gmail.com");
        await browser.EnterAsync("ada", Password);
        var user = await browser.UserAsync();

        using (var refused = await browser.SendAsync(HttpMethod.Post, "api/account/logins/google", new { password = "wrong" }))
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await browser.LinkAsync(Password), Is.EqualTo("/profile"));
        Assert.That(await browser.LoginsAsync(), Is.EqualTo("""[{"provider":"google"}]"""));
        Assert.That(await browser.LinkAsync(Password), Is.EqualTo("/profile"), "once more changes nothing");

        using var other = app.OpenBrowser("ada-1", "somebody@gmail.com");
        await other.SignInAsync();
        Assert.That(await other.UserAsync(), Is.EqualTo(user));

        using (var removed = await browser.SendAsync(HttpMethod.Delete, "api/account/logins/google"))
            Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        using (var again = await browser.SendAsync(HttpMethod.Delete, "api/account/logins/google"))
            Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await browser.LoginsAsync(), Is.EqualTo("[]"));
        Assert.That(await other.SignInAsync(), Is.EqualTo(failed("newUsersNotAllowed")));
        Assert.That(await eventsAsync(), Is.EqualTo(["LoginLinked self at google", "LoginUnlinked self at google"]), "one for each change");
    }

    [Test]
    public async Task Without_its_event_a_login_is_neither_linked_nor_removed()
    {
        await using var app = await startAsync();
        await addAsync("ada");
        using var browser = app.OpenBrowser("ada-1");
        await browser.EnterAsync("ada", Password);
        _broken.Kind = AccountEventKind.LoginLinked;
        Assert.That(await browser.LinkAsync(Password), Is.EqualTo("/profile?provider=google&error=failed"));
        Assert.That(await browser.LoginsAsync(), Is.EqualTo("[]"));

        _broken.Kind = AccountEventKind.LoginUnlinked;
        Assert.That(await browser.LinkAsync(Password), Is.EqualTo("/profile"));
        using var refused = await browser.SendAsync(HttpMethod.Delete, "api/account/logins/google");
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(await browser.LoginsAsync(), Is.EqualTo("""[{"provider":"google"}]"""));
        Assert.That(await eventsAsync(), Is.EqualTo(["LoginLinked self at google"]));
    }

    [Test]
    public async Task A_login_belongs_to_one_account_and_an_account_has_one_of_each_provider()
    {
        await using var app = await startAsync();
        var ada = await addAsync("ada");
        await linkAsync(ada, "ada-1");
        await addAsync("ben");
        using var ben = app.OpenBrowser("ada-1");
        await ben.EnterAsync("ben", Password);
        Assert.That(await ben.LinkAsync(Password), Is.EqualTo("/profile?provider=google&error=linkedToAnotherAccount"));
        using var second = app.OpenBrowser("ada-2");
        await second.EnterAsync("ada", Password);
        Assert.That(await second.LinkAsync(Password), Is.EqualTo("/profile?provider=google&error=alreadyLinked"));
        Assert.That(await second.LoginsAsync(), Is.EqualTo("""[{"provider":"google"}]"""));
    }

    [Test]
    public async Task Of_many_links_at_once_one_wins()
    {
        await using var app = await startAsync();
        await addAsync("ada");
        var browsers = Enumerable.Range(0, 6).Select(i => app.OpenBrowser($"ada-{i}")).ToArray();
        var atGoogle = new List<Uri>();
        foreach (var browser in browsers)
        {
            await browser.EnterAsync("ada", Password);
            atGoogle.Add(await browser.BeginLinkAsync(Password));
        }
        var pages = await Task.WhenAll(browsers.Zip(atGoogle, (browser, there) => browser.ComeBackAsync(there)));
        Assert.That(pages.Order(StringComparer.Ordinal), Is.EqualTo(new[] { "/profile" }.Concat(Enumerable.Repeat("/profile?provider=google&error=alreadyLinked", 5))));
        Assert.That(await eventsAsync(), Is.EqualTo(["LoginLinked self at google"]));
        foreach (var browser in browsers)
            browser.Dispose();
    }

    [Test]
    public async Task A_link_belongs_to_the_session_that_began_it()
    {
        await using var app = await startAsync();
        await addAsync("ada");
        await addAsync("ben");
        using var browser = app.OpenBrowser("ada-1");
        await browser.EnterAsync("ada", Password);
        var there = await browser.BeginLinkAsync(Password);
        // Ben signs in here before ada comes back.
        await browser.EnterAsync("ben", Password);
        Assert.That(await browser.ComeBackAsync(there), Is.EqualTo("/profile?provider=google&error=expired"));
        Assert.That(await browser.LoginsAsync(), Is.EqualTo("[]"));
    }

    [Test]
    public async Task A_link_does_not_outlive_the_session_that_a_new_password_ends([Values] bool isAtOnce)
    {
        await using var app = await startAsync(race: true);
        await addAsync("ada");
        using var stranger = app.OpenBrowser("stranger-1");
        await stranger.EnterAsync("ada", Password);
        using var owner = app.OpenBrowser("ada-1");
        await owner.EnterAsync("ada", Password);
        var there = await stranger.BeginLinkAsync(Password);
        if (isAtOnce)
            _race.Action = changePasswordAsync;
        else
            await changePasswordAsync();
        Assert.That(await stranger.ComeBackAsync(there), Is.EqualTo("/profile?provider=google&error=expired"));
        Assert.That(await owner.LoginsAsync(), Is.EqualTo("[]"));
        Assert.That(await eventsAsync(), Is.Empty);

        async Task changePasswordAsync()
        {
            using var changed = await owner.SendAsync(HttpMethod.Put, "api/account/password", new { password = Password, newPassword = "battery staple" });
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        }
    }

    [Test]
    public async Task A_reset_that_proves_the_address_says_that_it_removes_the_logins()
    {
        await using var app = await startAsync();
        var ada = AccountsDatabase.NewAccount("ada", ComparisonForm.Of("ada@example.com"));
        await _database.AddAsync(ada);
        await linkAsync(ada, "stranger-1");
        await linkAsync(ada, "stranger-2", "okta");
        string token;
        await using (var scope = app.App.Services.CreateAsyncScope())
            token = await scope.ServiceProvider.GetRequiredService<IAccountTokenService>()
                .CreateAsync(ada.Id, AccountTokenPurpose.ResetPassword, ada.EmailKey, default);
        await using var db = _database.Open();
        _broken.Kind = AccountEventKind.LoginUnlinked;
        Assert.That(await resetAsync(), Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(await db.AccountLogins.CountAsync(), Is.EqualTo(2));

        _broken.Kind = null;
        Assert.That(await resetAsync(), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await db.AccountLogins.AnyAsync(), Is.False);
        Assert.That(await eventsAsync(), Is.EqualTo(["LoginUnlinked nobody at google", "LoginUnlinked nobody at okta"]));

        async Task<HttpStatusCode> resetAsync()
        {
            using var answer = await app.App.PostAsync("api/account/password/reset", new { token, newPassword = "battery staple" });
            return answer.StatusCode;
        }
    }

    [Test]
    public async Task Without_a_password_a_link_needs_a_new_sign_in()
    {
        await using var app = await startAsync($";{ProviderTestApp.On("Okta", "OktaDomain=https://example.okta.com")}");
        using var browser = app.OpenBrowser("ada-1");
        await browser.SignInAsync();
        using (var begun = await browser.SendAsync(HttpMethod.Post, "api/account/logins/okta", new { returnUrl = "/profile" }))
            Assert.That(begun.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        app.Clock.Ahead = TimeSpan.FromMinutes(6);
        using (var late = await browser.SendAsync(HttpMethod.Post, "api/account/logins/okta", new { returnUrl = "/profile" }))
        {
            Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await late.Content.ReadAsStringAsync(), Does.Contain("Sign in again first"));
        }
    }

    [Test]
    public async Task The_last_way_to_sign_in_stays()
    {
        await using var app = await startAsync($";{ProviderTestApp.On("Microsoft", "TenantId=common")}", race: true);
        using var browser = app.OpenBrowser("ada-1");
        await browser.SignInAsync();
        Assert.That(await removeAsync("google"), Is.EqualTo(HttpStatusCode.Forbidden));

        await using var db = _database.Open();
        var ada = await db.Accounts.AsNoTracking().SingleAsync();
        await linkAsync(ada, "ada-2", "microsoft");
        // Each of two requests at once sees that there is another login.
        _race.Action = async () => Assert.That(await removeAsync("microsoft"), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await removeAsync("google"), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await browser.LoginsAsync(), Is.EqualTo("""[{"provider":"google"}]"""));

        // A login that is switched off opens nothing.
        await linkAsync(ada, "ada-3", "okta");
        Assert.That(await removeAsync("google"), Is.EqualTo(HttpStatusCode.Forbidden));
        await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.PasswordHash, "hash"));
        Assert.That(await removeAsync("google"), Is.EqualTo(HttpStatusCode.NoContent));

        async Task<HttpStatusCode> removeAsync(string provider)
        {
            using var response = await browser.SendAsync(HttpMethod.Delete, $"api/account/logins/{provider}");
            return response.StatusCode;
        }
    }

    [Test]
    public async Task The_login_of_the_directory_is_not_a_linked_one()
    {
        await using var app = await startAsync();
        var ada = await addAsync("ada");
        await linkAsync(ada, "1", "directory");
        using var browser = app.OpenBrowser("ada-1");
        await browser.EnterAsync("ada", Password);
        Assert.That(await browser.LoginsAsync(), Is.EqualTo("[]"));
        using var removed = await browser.SendAsync(HttpMethod.Delete, "api/account/logins/directory");
        Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private static string failed(string error) => $"/login?provider=google&error={error}&returnUrl=%2Fmembers";

    private async Task<PeopleTestApp> startAsync(string settings = "", bool allowsNewUsers = true, bool done = true, bool race = false)
    {
        var app = await PeopleTestApp.StartAsync(_database, ProviderTestApp.On("Google", $"AllowNewUsers={allowsNewUsers}") + settings, services =>
        {
            services.AddSingleton(_broken);
            services.AddScoped<IAccountEvents, WrittenEvents>();
            if (race)
                services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(_race));
        }, _directory);
        await using var db = _database.Open();
        if (done && !await db.AccountStates.AnyAsync(s => s.Name == AccountState.SetupDone))
            await _database.AddAsync(new AccountState { Name = AccountState.SetupDone });
        return app;
    }

    private async Task<Account> addAsync(string name)
    {
        var account = AccountsDatabase.NewAccount(name);
        account.PasswordHash = Passwords.Hash(Password);
        await _database.AddAsync(account);
        return account;
    }

    private Task linkAsync(Account account, string subject, string provider = "google")
    {
        var issuer = provider == "google" ? PeopleTestApp.Issuer : provider;
        return _database.AddAsync(new AccountLogin
        {
            Id = Guid.NewGuid(),
            AccountId = account.Id,
            Provider = provider,
            Issuer = issuer,
            Subject = subject,
            IdentityKey = AccountLogin.IdentityKeyOf(provider, issuer, subject)
        });
    }

    private async Task confirmAsync(Account account)
    {
        await using var db = _database.Open();
        await db.Accounts.Where(a => a.Id == account.Id).ExecuteUpdateAsync(set => set.SetProperty(a => a.ReservedEmailKey, account.EmailKey));
    }

    private async Task<string[]> eventsAsync()
    {
        await using var db = _database.Open();
        return [.. (await db.Members.Select(m => m.City).ToArrayAsync()).Order(StringComparer.Ordinal)];
    }

    private async Task<string[]> namesAsync()
    {
        await using var db = _database.Open();
        return await db.Accounts.Select(a => a.UserName).ToArrayAsync();
    }
}
