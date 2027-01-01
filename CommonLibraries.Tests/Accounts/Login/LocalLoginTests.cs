using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Login;

/// <summary>Setup, registration, login and limits on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class LocalLoginTests(DatabaseEngine engine)
{
    private const string Password = "correct horse";
    private const string Wrong = "battery staple";
    private const string Here = "203.0.113.7";
    private const string Elsewhere = "198.51.100.9";

    private AccountsDatabase _database = null!;
    private BrokenAudit _broken = null!;
    private TestClock _clock = null!;
    private BeforeTransaction _race = null!;
    private TestLog _log = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => (_database, _broken, _clock, _race, _log) = (new AccountsDatabase(engine), new BrokenAudit(), new TestClock(), new BeforeTransaction(), new TestLog());

    [TearDown]
    public async Task Stop()
    {
        await _database.DisposeAsync();
        _log.Dispose();
    }

    [Test]
    public async Task The_setup_creates_the_first_administrator_and_closes()
    {
        await using var app = await start();
        using var setup = await app.PostAsync("api/account/setup", new { userName = "Ada", password = Password });
        Assert.That(setup.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var ada = (await setup.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.That(ada.ToJsonString(), Does.Contain("\"userName\":\"Ada\"").And.Contain("\"email\":null").And.Contain("\"permissions\":[\"Public\",\"StockAdmin\",\"StockReader\",\"UserReader\",\"UserAdmin\",\"AuditReader\",\"SuperAdmin\"]"));
        Assert.That(await app.StatusOfAsync("test/admin", AccountsTestApp.CookieOf(setup)), Is.EqualTo(HttpStatusCode.OK));

        using var again = await app.PostAsync("api/account/setup", new { userName = "ben", password = Password });
        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        // Also when nobody is left.
        await using var db = _database.Open();
        Assert.That(await eventsOf(db), Is.EqualTo(["FirstAdministrator self [SuperAdmin]"]));
        await db.Accounts.ExecuteDeleteAsync();
        using var later = await app.PostAsync("api/account/setup", new { userName = "ben", password = Password });
        Assert.That(later.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Of_two_setups_at_once_on_two_servers_one_wins()
    {
        await using var first = await start();
        await using var second = await start(race: false);
        _race.Action = async () => Assert.That((await second.PostAsync("api/account/setup", new { userName = "ben", password = Password })).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var late = await first.PostAsync("api/account/setup", new { userName = "ada", password = Password });
        Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.Select(a => a.UserName).ToArrayAsync(), Is.EqualTo(["ben"]));
        Assert.That(await eventsOf(db), Is.EqualTo(["FirstAdministrator self [SuperAdmin]"]));
    }

    [Test]
    public async Task Many_setups_at_once_give_one_administrator()
    {
        await using var first = await start(race: false);
        await using var second = await start(race: false);
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            (i % 2 == 0 ? first : second).PostAsync("api/account/setup", new { userName = $"user{i}", password = Password })));
        Assert.That(answers.Select(a => (int)a.StatusCode).Order(), Is.EqualTo([200, .. Enumerable.Repeat(403, 7)]));
        await using var db = _database.Open();
        Assert.That(await db.AccountPermissions.CountAsync(p => p.Permission == "SuperAdmin"), Is.EqualTo(1));
    }

    [Test]
    public async Task Of_two_first_sign_ins_at_once_one_is_the_administrator_and_the_other_an_ordinary_user()
    {
        // As with a provider: whoever comes second gets an account too.
        await using var first = await start();
        await using var second = await start(race: false);
        _race.Action = () => create(second, "ben");
        await create(first, "ada");
        await using var db = _database.Open();
        Assert.That(await db.Accounts.Where(a => db.AccountPermissions.Any(r => r.AccountId == a.Id)).Select(a => a.UserName).ToArrayAsync(), Is.EqualTo(["ben"]));
        Assert.That(await eventsOf(db), Is.EqualTo(["Created self []", "FirstAdministrator self [SuperAdmin]"]));

        static async Task create(WebApplication app, string name)
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IAccountCreationService>().CreateAsync(new NewAccount(name) { Source = AccountSource.OAuth },
                FirstAdministrator.IfNone, null, CancellationToken.None);
        }
    }

    [Test]
    public async Task Visitors_register_and_are_signed_in()
    {
        await using var app = await start(done: true);
        using var ada = await register(app, "Ada");
        Assert.That(ada.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await ada.Content.ReadAsStringAsync(), Does.Contain("\"email\":\"Ada@example.com\",\"emailConfirmed\":false,\"permissions\":[\"Public\"]"));
        Assert.That(await app.StatusOfAsync("test/member", AccountsTestApp.CookieOf(ada)), Is.EqualTo(HttpStatusCode.OK));
        using var taken = await register(app, "ADA");
        Assert.That(taken.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.Select(a => a.Created).SingleAsync(), Is.EqualTo(DateTime.UtcNow).Within(1).Minutes);
        Assert.That(await eventsOf(db), Is.EqualTo(["Created self []"]));
    }

    [Test]
    public async Task Of_two_registrations_of_a_name_at_once_one_wins()
    {
        await using var first = await start(done: true);
        await using var second = await start(race: false);
        _race.Action = async () => (await register(second, "Ada")).EnsureSuccessStatusCode();
        using var late = await register(first, "ada");
        Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await using var db = _database.Open();
        Assert.That(await eventsOf(db), Is.EqualTo(["Created self []"]));
    }

    [Test]
    public async Task Nobody_registers_before_the_setup_or_when_it_is_switched_off_also_while_the_application_runs()
    {
        await using var app = await start();
        using var early = await register(app, "ada");
        Assert.That(early.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await AccountsTestApp.ErrorOfAsync(early), Does.Contain("The setup is not done yet"));
        await finishSetup();

        app.Configuration["LoginSettings:Local:AllowRegistration"] = "false";
        ((IConfigurationRoot)app.Configuration).Reload();
        using var closed = await register(app, "ada");
        Assert.That(closed.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await (await app.SendAsync(HttpMethod.Get, "api/account/methods")).Content.ReadAsStringAsync(), Does.Contain("\"registrationOpen\":false"));
        app.Configuration["LoginSettings:Local:AllowRegistration"] = "true";
        ((IConfigurationRoot)app.Configuration).Reload();
        using var open = await register(app, "ada");
        Assert.That(open.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Own_fields_are_saved_with_the_account_or_not_at_all()
    {
        await using var app = await start(done: true, profile: true);
        using var ada = await register(app, "ada", new { city = "Pécs" });
        Assert.That(await ada.Content.ReadAsStringAsync(), Does.Contain("\"profileComplete\":true"));
        using var ben = await register(app, "ben", new { city = "Atlantis" });
        Assert.That(ben.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), "the application refuses it");
        await using var db = _database.Open();
        Assert.That(await db.Accounts.Select(a => a.UserName).ToArrayAsync(), Is.EqualTo(["ada"]));

        using var eve = await register(app, "eve");
        var cookie = AccountsTestApp.CookieOf(eve);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Forbidden));
        using var completed = await app.SendJsonAsync(HttpMethod.Put, "api/account/profile", new { profile = new { city = "Wien" } }, cookie);
        Assert.That(await completed.Content.ReadAsStringAsync(), Does.Contain("\"displayName\":\"eve\"").And.Contain("\"profileComplete\":true"));
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Without_own_fields_only_the_display_name_changes()
    {
        await using var app = await start(done: true);
        using var refused = await register(app, "ada", new { city = "Pécs" });
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var ada = await register(app, "ada");
        using var changed = await app.SendJsonAsync(HttpMethod.Put, "api/account/profile", new { displayName = " Ada Lovelace " }, AccountsTestApp.CookieOf(ada));
        Assert.That(await changed.Content.ReadAsStringAsync(), Does.Contain("\"displayName\":\"Ada Lovelace\""));
        using var empty = await app.SendJsonAsync(HttpMethod.Put, "api/account/profile", new { displayName = " " }, AccountsTestApp.CookieOf(ada));
        Assert.That(empty.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task A_listener_that_fails_takes_the_account_back()
    {
        await using var app = await start(done: true);
        _broken.Kind = AccountEventKind.Created;
        using var failed = await register(app, "ada");
        Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.AnyAsync(), Is.False);
        _broken.Kind = null;
        using var ada = await register(app, "ada");
        Assert.That(ada.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_wrong_password_an_unknown_name_and_waiting_get_the_same_answer()
    {
        await using var app = await start(done: true, sender: Here);
        await addAda();
        using var right = await signIn(app, " ADA ", Password);
        Assert.That(right.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await app.StatusOfAsync("test/member", AccountsTestApp.CookieOf(right)), Is.EqualTo(HttpStatusCode.OK));

        var answers = new HashSet<string>();
        foreach (var name in new[] { "ada", "nobody" })
            for (var i = 0; i < 10; i++)
            {
                using var refused = await signIn(app, name, Wrong);
                Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                answers.Add(await AccountsTestApp.ErrorOfAsync(refused));
            }
        using var waiting = await signIn(app, "ada", Password);
        answers.Add(await AccountsTestApp.ErrorOfAsync(waiting));
        Assert.That(answers, Has.Count.EqualTo(1));
        Assert.That(waiting.Headers.Contains("Set-Cookie"), Is.False);

        await using var db = _database.Open();
        Assert.That(await db.AccountAttempts.CountAsync(), Is.EqualTo(10), "five for each name, because who waits adds none");
        Assert.That(await eventsOf(db), Is.EqualTo(["SignInBlocked nobody []"]), "once, and not for the unknown name");
        Assert.That(_log.Text, Does.Not.Contain("The event SignInBlocked"), "a listener that failed for the unknown name");

        await using var elsewhere = await start(sender: Elsewhere);
        using var other = await signIn(elsewhere, "ada", Password);
        Assert.That(other.StatusCode, Is.EqualTo(HttpStatusCode.OK), "a stranger does not lock the person out");
        _clock.Ahead = TimeSpan.FromMinutes(16);
        using var later = await signIn(app, "ada", Password);
        Assert.That(later.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Every_refusal_takes_equally_long()
    {
        await using var app = await start(done: true, sender: Here);
        await addAda();
        var clock = app.Services.GetRequiredService<InstantClock>();
        using (await signIn(app, "ada", Password))
            Assert.That(clock.Elapsed, Is.EqualTo(TimeSpan.Zero), "the right password does not wait");
        // The fifth writes that the login is blocked, and the sixth has to wait without a look at the password.
        foreach (var name in new[] { "nobody", "ada" })
            for (var i = 0; i < 6; i++)
            {
                var begun = clock.Elapsed;
                using var refused = await signIn(app, name, Wrong);
                Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(clock.Elapsed - begun, Is.EqualTo(TimeSpan.FromSeconds(1)), name);
            }
    }

    [Test]
    public async Task The_right_password_forgets_earlier_mistakes()
    {
        await using var app = await start(done: true, sender: Here);
        await addAda();
        for (var round = 0; round < 3; round++)
        {
            for (var i = 0; i < 4; i++)
                (await signIn(app, "ada", Wrong)).Dispose();
            using var right = await signIn(app, "ada", Password);
            Assert.That(right.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }

    [Test]
    public async Task Attempts_at_the_same_moment_all_count()
    {
        await using var first = await start(done: true, sender: Here);
        await using var second = await start(sender: Here);
        await addAda();
        await Task.WhenAll(signIn(first, "ada", Wrong), signIn(second, "ada", Wrong));
        await using var db = _database.Open();
        Assert.That(await db.AccountAttempts.CountAsync(), Is.EqualTo(2));
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => signIn(i % 2 == 0 ? first : second, "ada", Wrong)));
        Assert.That(await db.AccountAttempts.CountAsync(), Is.InRange(2, 5), "never more than the limit");
    }

    [Test]
    public async Task One_client_cannot_try_many_names()
    {
        await using var app = await start(new() { ["Limits:MaxFailuresPerClient"] = "3" }, done: true, sender: Here);
        await addAda();
        for (var i = 0; i < 3; i++)
            (await signIn(app, $"user{i}", Wrong)).Dispose();
        using var refused = await signIn(app, "ada", Password);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Registrations_have_a_limit()
    {
        await using var app = await start(new() { ["Limits:MaxRequestsPerClient"] = "2" }, done: true, sender: Here);
        await addAda();
        Assert.That((int)(await register(app, "ben")).StatusCode, Is.EqualTo(200));
        Assert.That((int)(await register(app, "ada")).StatusCode, Is.EqualTo(409), "counts too, or names could be tried without end");
        Assert.That((int)(await register(app, "eve")).StatusCode, Is.EqualTo(429));
        Assert.That((int)(await signIn(app, "ada", Password)).StatusCode, Is.EqualTo(200));
    }

    [Test]
    public async Task A_listener_that_fails_does_not_change_the_answer_of_a_login()
    {
        await using var app = await start(done: true, sender: Here);
        await addAda();
        _broken.Kind = AccountEventKind.SignInBlocked;
        for (var i = 0; i < 5; i++)
            Assert.That((await signIn(app, "ada", Wrong)).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(_log.Text, Does.Contain("Warning: The event SignInBlocked of account").And.Contain("The audit is full."));
    }

    [Test]
    public async Task Somebody_with_the_right_password_learns_why_they_cannot_sign_in()
    {
        await using var app = await start(new() { ["Local:RequireConfirmedEmail"] = "true", ["HttpSettings:PublicUrl"] = "https://shop.example.com" },
            done: true, mail: new TestMailServer { IsSet = true });
        var ada = await addAda();
        using var unconfirmed = await signIn(app, "ada", Password);
        Assert.That(unconfirmed.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await AccountsTestApp.ErrorOfAsync(unconfirmed), Does.Contain("Confirm the email address first"));
        await _database.AddAsync(new AccountPermission { AccountId = ada.Id, Permission = "SuperAdmin" });
        using var administrator = await signIn(app, "ada", Password);
        Assert.That(administrator.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        await using var db = _database.Open();
        await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, true));
        using var disabled = await signIn(app, "ada", Password);
        Assert.That(disabled.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var wrong = await signIn(app, "ada", Wrong);
        Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Accounts_of_other_logins_have_no_password_here()
    {
        await using var app = await start(done: true);
        var ada = AccountsDatabase.NewAccount("ada");
        // The source alone decides, also when there is a password.
        (ada.Source, ada.PasswordHash) = (AccountSource.OAuth, Passwords.Hash(Password));
        await _database.AddAsync(ada);
        using var refused = await signIn(app, "ada", Password);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task An_old_hash_is_replaced_at_the_next_sign_in()
    {
        await using var app = await start(done: true);
        var old = new PasswordHasher<object>(Options.Create(new PasswordHasherOptions { IterationCount = 1000 })).HashPassword(new object(), Password);
        await addAda(old);
        for (var i = 0; i < 2; i++)
            Assert.That((await signIn(app, "ada", Password)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        var hash = (await db.Accounts.SingleAsync()).PasswordHash;
        Assert.That(hash, Is.Not.EqualTo(old));
        Assert.That(Passwords.IsRight(hash, Password, out var isOutdated) && !isOutdated, Is.True);
    }

    [Test]
    public async Task Nothing_works_here_when_local_accounts_are_off()
    {
        await using var app = await start(new()
        {
            ["Local:Enabled"] = "false",
            ["OAuthSettings:Google:Enabled"] = "true",
            ["OAuthSettings:Google:AppId"] = "id",
            ["OAuthSettings:Google:AppSecret"] = "hidden"
        });
        Assert.That((await app.PostAsync("api/account/setup", new { userName = "ada", password = Password })).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await finishSetup();
        await addAda();
        Assert.That((await register(app, "ben")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await signIn(app, "ada", Password)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private async Task<WebApplication> start(Dictionary<string, string?>? settings = null, bool done = false, string? sender = null, bool race = true,
        bool profile = false, TestMailServer? mail = null)
    {
        var app = await AccountsTestApp.StartAsync(_database, settings, sender, mail, log: _log, accounts: a =>
        {
            if (profile)
                a.UseProfile<NewMember, MemberProfile>();
        }, builder: b =>
        {
            b.Services.AddSingleton<TimeProvider>(_clock);
            b.Services.AddSingleton(_broken);
            // With own fields, the rows of the audit would be those of the profile.
            if (!profile)
                b.Services.AddScoped<IAccountEvents, TestAudit>();
            if (race)
                b.Services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(_race));
        });
        if (done)
            await finishSetup();
        return app;
    }

    private Task finishSetup() => _database.AddAsync(new AccountState { Name = AccountState.SetupDone });

    private async Task<Account> addAda(string? hash = null)
    {
        var ada = AccountsDatabase.NewAccount("ada");
        ada.PasswordHash = hash ?? Passwords.Hash(Password);
        await _database.AddAsync(ada);
        return ada;
    }

    private static Task<HttpResponseMessage> register(WebApplication app, string name, object? profile = null) =>
        app.PostAsync("api/account/register", new { userName = name, email = $"{name}@example.com", password = Password, profile });

    private static Task<HttpResponseMessage> signIn(WebApplication app, string name, string password) =>
        app.PostAsync("api/account/login", new { userName = name, password });

    private static Task<string[]> eventsOf(AccountsTestDbContext db) => db.Members.Select(m => m.City).OrderBy(c => c).ToArrayAsync();
}
