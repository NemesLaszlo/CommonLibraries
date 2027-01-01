using System.Net;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Accounts;

/// <summary>Accounts that go, on each engine. The others than SQLite run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class DeleteAccountTests(DatabaseEngine engine)
{
    private const string Password = "correct horse";
    private const string SuperAdmin = "SuperAdmin";

    private AccountsDatabase _database = null!;
    private BeforeTransaction _race = null!;
    private BrokenAudit _broken = null!;
    private EraserPlan _plan = null!;
    private TestLog _log = null!;
    private WebApplication _app = null!;
    private WebApplication _other = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        (_database, _race, _broken) = (new AccountsDatabase(engine, inFile: true), new BeforeTransaction(), new BrokenAudit());
        (_plan, _log) = (new EraserPlan(), new TestLog());
        _app = await start(b => b.Services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(_race)));
        _other = await start(_ => { });

        Task<WebApplication> start(Action<WebApplicationBuilder> more) => AccountsTestApp.StartAsync(_database, sender: "203.0.113.7", log: _log,
            accounts: a => a.UseProfile<NewMember, MemberProfile>().DeleteDataWith<TestEraser>(), builder: b =>
            {
                b.Services.AddSingleton(_broken).AddSingleton(_plan);
                b.Services.AddScoped<IAccountEvents, LastingAudit>();
                more(b);
            });
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _other.DisposeAsync();
        await _database.DisposeAsync();
        _log.Dispose();
    }

    [Test]
    public async Task Everything_of_the_own_account_goes_and_what_the_application_keeps_stays()
    {
        var (ada, ben) = (await addAsync("ada", SuperAdmin), await addAsync("ben"));
        var (adas, bens) = (await _app.SignInAsync(ada.Id), await _app.SignInAsync(ben.Id));
        Assert.That(await _app.StatusOfAsync("test/profile", bens), Is.EqualTo(HttpStatusCode.OK));
        var deleted = new List<(Guid Id, bool IsGone)>();
        _plan.Files = async id => deleted.Add((id, !await existsAsync(ben)));

        using var answer = await deleteOwnAsync(_app, bens);
        Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(AccountsTestApp.CookieOf(answer), Is.EqualTo($"{AccountsTestApp.Cookie}="), "the browser forgets it");
        Assert.That(deleted, Is.EqualTo([(ben.Id, true)]), "files after the commit");
        Assert.That(await _app.StatusOfAsync("test/profile", bens), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await _app.StatusOfAsync("test/profile", adas), Is.EqualTo(HttpStatusCode.OK));

        Assert.That(await rowsAsync(ben), Is.EqualTo("0 orders, 0 posts, 0 members, 0 sessions, 0 logins, 0 attempts, Deleted self []"));
        Assert.That(await rowsAsync(ada), Is.EqualTo("1 orders, 1 posts, 1 members, 1 sessions, 1 logins, 0 attempts, "));
        await using var db = _database.Open();
        Assert.That(await db.ShopOrders.CountAsync(), Is.EqualTo(2), "the order of ben stays without the account");
        Assert.That(await db.PostComments.CountAsync(), Is.EqualTo(1));
        Assert.That(_log.Text, Does.Not.Contain("Error:"));

        var again = await _app.Services.CreateScope().ServiceProvider.GetRequiredService<IAccountCreationService>()
            .CreateAsync(new NewAccount("ben"), FirstAdministrator.Never, null, CancellationToken.None);
        Assert.That(again, Is.Not.EqualTo(ben.Id), "the name is free, and the new account has nothing of the old one");
    }

    [TestCase("""{"password":"wrong horse"}""")]
    [TestCase("""{"password":null}""")]
    [TestCase("{}")]
    [TestCase("")]
    public async Task The_owner_has_to_know_the_password(string body)
    {
        var ben = await addAsync("ben");
        using var refused = await _app.SendJsonAsync(HttpMethod.Delete, "api/account/me", body, await _app.SignInAsync(ben.Id));
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await isUntouchedAsync(ben), Is.True);
    }

    [Test]
    public async Task Without_a_password_a_new_sign_in_shows_who_it_is([Values] bool isRecent)
    {
        var ben = await _database.AddAccountAsync("ben");
        var bens = await _app.SignInAsync(ben.Id);
        await using var db = _database.Open();
        await db.AccountSessions.ExecuteUpdateAsync(set => set.SetProperty(s => s.Created, DateTime.UtcNow.AddMinutes(isRecent ? -4 : -6)));
        using var answer = await _app.SendAsync(HttpMethod.Delete, "api/account/me", bens);
        Assert.That(answer.StatusCode, Is.EqualTo(isRecent ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden));
        Assert.That(await existsAsync(ben), Is.Not.EqualTo(isRecent));
    }

    [Test]
    public async Task Whoever_was_disabled_cannot_take_the_account_away()
    {
        var ben = await _database.AddAccountAsync("ben");
        var bens = await _app.SignInAsync(ben.Id);
        // This server still remembers the session.
        Assert.That(await _app.StatusOfAsync("test/profile", bens), Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, true));
        using var refused = await _app.SendAsync(HttpMethod.Delete, "api/account/me", bens);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await existsAsync(ben), Is.True);
    }

    [Test]
    public async Task A_new_password_at_this_moment_keeps_the_account()
    {
        var ben = await addAsync("ben");
        var (bens, stolen) = (await _other.SignInAsync(ben.Id), await _app.SignInAsync(ben.Id));
        _race.Action = async () =>
        {
            using var changed = await _other.SendJsonAsync(HttpMethod.Put, "api/account/password",
                new { password = Password, newPassword = "battery staple" }, bens);
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        };
        using var refused = await deleteOwnAsync(_app, stolen);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await isUntouchedAsync(ben), Is.True);
    }

    [Test]
    public async Task A_deletion_waits_for_a_new_password_that_is_being_stored()
    {
        var ben = await addAsync("ben");
        var (bens, stolen) = (await _app.SignInAsync(ben.Id), await _other.SignInAsync(ben.Id));
        Task<HttpResponseMessage>? late = null;
        _race.AtCommit = async () =>
        {
            late = Task.Run(() => deleteOwnAsync(_other, stolen));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(late.IsCompleted, Is.False);
        };
        using var changed = await _app.SendJsonAsync(HttpMethod.Put, "api/account/password",
            new { password = Password, newPassword = "battery staple" }, bens);
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        using var refused = await late!;
        // The password is wrong already when it was looked at only after the change, as with SQLite.
        Assert.That(refused.StatusCode, Is.AnyOf(HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest));
        Assert.That(await isUntouchedAsync(ben), Is.True);
    }

    [Test]
    public async Task Administrators_delete_others_but_not_everybody()
    {
        var (ada, eve) = (await addAsync("ada", SuperAdmin), await addAsync("eve", "UserAdmin"));
        var (ben, joe) = (await addAsync("ben"), await addAsync("joe", "StockReader"));
        var (adas, eves) = (await _app.SignInAsync(ada.Id), await _app.SignInAsync(eve.Id));
        Assert.That(await deleteAsync(joe.Id, eves), Is.EqualTo(HttpStatusCode.Forbidden), "holds more than Public");
        Assert.That(await deleteAsync(ada.Id, eves), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await deleteAsync(ada.Id, adas), Is.EqualTo(HttpStatusCode.Forbidden), "nobody has asked for the password");
        Assert.That(await deleteAsync(Guid.NewGuid(), adas), Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await deleteAsync(ben.Id, eves), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await deleteAsync(joe.Id, adas), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await rowsAsync(ben), Does.StartWith("0 orders, 0 posts").And.EndWith("Deleted other []"));
        Assert.That(await existsAsync(ada) && await existsAsync(eve), Is.True);
    }

    [Test]
    public async Task An_administrator_who_is_none_any_more_deletes_nobody()
    {
        var (ada, ben, joe) = (await addAsync("ada", SuperAdmin), await addAsync("ben", SuperAdmin), await addAsync("joe"));
        var (adas, bens) = (await _app.SignInAsync(ada.Id), await _other.SignInAsync(ben.Id));
        _race.Action = async () =>
        {
            using var taken = await _other.SendJsonAsync(HttpMethod.Put, $"api/account/users/{ada.Id}/permissions",
                new { permissions = Array.Empty<string>() }, bens);
            Assert.That(taken.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        };
        Assert.That(await deleteAsync(joe.Id, adas), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await isUntouchedAsync(joe), Is.True);
    }

    [Test]
    public async Task The_last_administrator_cannot_go([Values(SuperAdmin, "superadmin")] string asWritten)
    {
        var (ada, ben) = (await addAsync("ada", asWritten), await addAsync("ben", asWritten));
        await using (var db = _database.Open())
            await db.Accounts.Where(a => a.Id == ben.Id).ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, true));
        var adas = await _app.SignInAsync(ada.Id);
        using (var refused = await deleteOwnAsync(_app, adas))
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), "the other one is disabled");
        Assert.That(await isUntouchedAsync(ada), Is.True);
        await using (var db = _database.Open())
            await db.Accounts.Where(a => a.Id == ben.Id).ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, false));
        using var gone = await deleteOwnAsync(_app, adas);
        Assert.That(gone.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task Of_two_administrators_who_go_at_once_one_stays([Values] bool deleteEachOther)
    {
        var (ada, ben) = (await addAsync("ada", SuperAdmin), await addAsync("ben", SuperAdmin));
        var (adas, bens) = (await _app.SignInAsync(ada.Id), await _other.SignInAsync(ben.Id));
        Task<HttpStatusCode>? late = null;
        _race.AtCommit = async () =>
        {
            late = Task.Run(() => goAsync(_other, bens, ada));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(late.IsCompleted, Is.False, "It has to wait, or it would count an administrator who is just going.");
        };
        Assert.That(await goAsync(_app, adas, ben), Is.EqualTo(HttpStatusCode.NoContent));
        // Who was deleted has no session, or no permission when it was read before.
        Assert.That(await late!, deleteEachOther
            ? Is.AnyOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized)
            : Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await existsAsync(ada), Is.EqualTo(deleteEachOther));
        Assert.That(await existsAsync(ben), Is.Not.EqualTo(deleteEachOther));

        async Task<HttpStatusCode> goAsync(WebApplication app, string cookie, Account other)
        {
            using var answer = deleteEachOther
                ? await app.SendAsync(HttpMethod.Delete, $"api/account/users/{other.Id}", cookie)
                : await deleteOwnAsync(app, cookie);
            return answer.StatusCode;
        }
    }

    [TestCase("Posts", "Posts.AuthorId", Description = "with a foreign key")]
    [TestCase("ShopOrders", "ShopOrders.AccountId", Description = "without one")]
    public async Task A_forgotten_table_stops_the_deletion_and_is_named(string table, string column)
    {
        var ben = await addAsync("ben");
        _plan.Forgets.Add(table);
        using var failed = await deleteOwnAsync(_app, await _app.SignInAsync(ben.Id));
        Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(_log.Text, Does.Contain($"because these columns still have it: {column}. TestEraser has to"));
        Assert.That(await isUntouchedAsync(ben), Is.True);
        Assert.That(_plan.Calls, Is.EqualTo(1), "a new try would not help");
    }

    [Test]
    public async Task An_application_without_an_eraser_is_told_what_is_left()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        var ben = await addAsync("ben");
        Assert.That(() => serviceAsync(app, s => s.DeleteAsync(ben.Id)), Throws.InvalidOperationException.With.Message
            .Contains("Posts.AuthorId, ShopOrders.AccountId. An IAccountDataEraser has to"));
        Assert.That(await isUntouchedAsync(ben), Is.True);
    }

    [Test]
    public async Task Rows_that_others_add_meanwhile_need_another_try([Values(1, 2)] int times)
    {
        var ben = await addAsync("ben");
        _plan.TimesWithNewComment = times;
        using var answer = await deleteOwnAsync(_app, await _app.SignInAsync(ben.Id));
        Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(_plan.Calls, Is.EqualTo(times + 1));
        Assert.That(await rowsAsync(ben), Is.EqualTo("0 orders, 0 posts, 0 members, 0 sessions, 0 logins, 0 attempts, Deleted self []"), "one event");
    }

    [Test]
    public async Task After_three_tries_nothing_is_deleted_and_the_user_can_try_again()
    {
        var ben = await addAsync("ben");
        _plan.TimesWithNewComment = 3;
        var bens = await _app.SignInAsync(ben.Id);
        using (var busy = await deleteOwnAsync(_app, bens))
            Assert.That(busy.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(_plan.Calls, Is.EqualTo(3));
        Assert.That(_log.Text, Does.Contain($"Account {ben.Id} was not deleted in 3 tries"));
        Assert.That(await isUntouchedAsync(ben), Is.True);
        using var answer = await deleteOwnAsync(_app, bens);
        Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task A_row_that_needs_the_account_waits_and_finds_it_gone()
    {
        var ben = await addAsync("ben");
        Task? late = null;
        _plan.AtTheEnd = async () =>
        {
            // The eraser has read the posts already, and would not find this one.
            late = Task.Run(() => _database.AddAsync(new Post { AuthorId = ben.Id }));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(late.IsCompleted, Is.False);
        };
        using var answer = await deleteOwnAsync(_app, await _app.SignInAsync(ben.Id));
        Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        // An engine that keeps the new row while its author is looked up has a deadlock instead, and one of the two begins again.
        Assert.That(_plan.Calls, Is.LessThanOrEqualTo(2));
        var refused = await Assert.CatchAsync(() => late!);
        Assert.That(refused!.IsForeignKeyViolation() || refused!.IsDeadlock(), Is.True);
    }

    [Test]
    public async Task Whoever_writes_during_deletions_never_breaks_one()
    {
        var people = new List<Account>();
        for (var i = 0; i < 6; i++)
            people.Add(await addAsync($"user{i}"));
        Guid[] posts;
        await using (var db = _database.Open())
            posts = await db.Posts.Select(p => p.Id).ToArrayAsync();
        using var done = new CancellationTokenSource();
        var refusals = 0;
        var writers = Enumerable.Range(0, 3).Select(n => Task.Run(async () =>
        {
            for (var i = n; !done.IsCancellationRequested; i++)
                try
                {
                    await _database.AddAsync(i % 2 == 0
                        ? new PostComment { PostId = posts[i % posts.Length] }
                        : new Post { AuthorId = people[i % people.Count].Id });
                }
                catch (Exception ex) when (ex.IsForeignKeyViolation() || ex.IsDeadlock())
                {
                    Interlocked.Increment(ref refusals);
                }
        })).ToArray();

        foreach (var person in people)
        {
            HttpStatusCode status;
            do
                status = await serviceStatusAsync(person);
            while (status == HttpStatusCode.Conflict);
            Assert.That(status, Is.EqualTo(HttpStatusCode.NoContent));
        }
        await Task.Delay(200);
        await done.CancelAsync();
        await Task.WhenAll(writers);
        Assert.That(refusals, Is.Positive, "the writers were there");
        await using var left = _database.Open();
        Assert.That(await left.Accounts.AnyAsync() || await left.Posts.AnyAsync() || await left.PostComments.AnyAsync(), Is.False);

        async Task<HttpStatusCode> serviceStatusAsync(Account account)
        {
            try
            {
                await serviceAsync(_other, s => s.DeleteAsync(account.Id));
                return HttpStatusCode.NoContent;
            }
            catch (AppException ex)
            {
                return (HttpStatusCode)ex.StatusCode;
            }
        }
    }

    [Test]
    public async Task Nothing_is_deleted_when_the_audit_cannot_be_written()
    {
        var ben = await addAsync("ben");
        _broken.Kind = AccountEventKind.Deleted;
        using var failed = await deleteOwnAsync(_app, await _app.SignInAsync(ben.Id));
        Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(await isUntouchedAsync(ben), Is.True);
    }

    [Test]
    public async Task Files_that_cannot_be_deleted_are_logged_and_the_account_is_gone()
    {
        var ben = await addAsync("ben");
        _plan.Files = _ => throw new IOException("The store does not answer.");
        using var answer = await deleteOwnAsync(_app, await _app.SignInAsync(ben.Id));
        Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await existsAsync(ben), Is.False);
        Assert.That(_log.Text, Does.Contain($"Error: Account {ben.Id} is deleted, but TestEraser could not delete its files"));
    }

    [Test]
    public async Task A_job_deletes_without_an_actor_and_this_server_forgets_the_session_at_once()
    {
        var ben = await addAsync("ben");
        var bens = await _app.SignInAsync(ben.Id);
        Assert.That(await _app.StatusOfAsync("test/profile", bens), Is.EqualTo(HttpStatusCode.OK));
        using (await _app.PostAsync("api/account/login", new { userName = "ben", password = "wrong horse" }))
            Assert.That(await rowsAsync(ben), Does.Contain("1 attempts"));
        await serviceAsync(_app, s => s.DeleteAsync(ben.Id));
        Assert.That(await _app.StatusOfAsync("test/profile", bens), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await rowsAsync(ben), Does.EndWith("0 attempts, Deleted nobody []"));
        var gone = await Assert.CatchAsync<AppException>(() => serviceAsync(_app, s => s.DeleteAsync(ben.Id)));
        Assert.That(gone!.StatusCode, Is.EqualTo(404));
    }

    [Test]
    public async Task A_change_of_the_profile_that_is_on_its_way_finds_the_session_ended()
    {
        var ben = await addAsync("ben");
        var bens = await _app.SignInAsync(ben.Id);
        _race.Action = () => serviceAsync(_other, s => s.DeleteAsync(ben.Id));
        using var late = await _app.SendJsonAsync(HttpMethod.Put, "api/account/profile",
            new { displayName = "Ben", profile = new { city = "Rome" } }, bens);
        Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    // An account with a row in every table.
    private async Task<Account> addAsync(string name, params string[] permissions)
    {
        var account = AccountsDatabase.NewAccount(name);
        account.PasswordHash = Passwords.Hash(Password);
        var post = new Post { Id = Guid.NewGuid(), AuthorId = account.Id };
        await _database.AddAsync([account, new Member { AccountId = account.Id }, new ShopOrder { AccountId = account.Id },
            post, new PostComment { PostId = post.Id },
            new AccountLogin { AccountId = account.Id, Provider = "google", Issuer = "i", Subject = name, IdentityKey = name },
            .. permissions.Select(p => new AccountPermission { AccountId = account.Id, Permission = p })]);
        return account;
    }

    private static Task<HttpResponseMessage> deleteOwnAsync(WebApplication app, string cookie) =>
        app.SendJsonAsync(HttpMethod.Delete, "api/account/me", new { password = Password }, cookie);

    private async Task<HttpStatusCode> deleteAsync(Guid accountId, string cookie)
    {
        using var answer = await _app.SendAsync(HttpMethod.Delete, $"api/account/users/{accountId}", cookie);
        return answer.StatusCode;
    }

    private static async Task serviceAsync(WebApplication app, Func<IAccountService, Task> work)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<IAccountService>());
    }

    private async Task<bool> existsAsync(Account account)
    {
        await using var db = _database.Open();
        return await db.Accounts.AnyAsync(a => a.Id == account.Id);
    }

    private async Task<bool> isUntouchedAsync(Account account)
    {
        await using var db = _database.Open();
        return await db.Accounts.AnyAsync(a => a.Id == account.Id && a.UserNameKey == account.UserNameKey)
            && await db.Posts.AnyAsync(p => p.AuthorId == account.Id && db.PostComments.Any(c => c.PostId == p.Id))
            && await db.ShopOrders.AnyAsync(o => o.AccountId == account.Id)
            && !await db.AuditLines.AnyAsync(l => l.AccountId == account.Id);
    }

    private async Task<string> rowsAsync(Account account)
    {
        await using var db = _database.Open();
        return $"{await db.ShopOrders.CountAsync(o => o.AccountId == account.Id)} orders, " +
            $"{await db.Posts.CountAsync(p => p.AuthorId == account.Id)} posts, " +
            $"{await db.Members.CountAsync(m => m.AccountId == account.Id)} members, " +
            $"{await db.AccountSessions.CountAsync(s => s.AccountId == account.Id)} sessions, " +
            $"{await db.AccountLogins.CountAsync(l => l.AccountId == account.Id)} logins, " +
            $"{await db.AccountAttempts.CountAsync(a => a.NameKey == account.UserNameKey)} attempts, " +
            string.Join(' ', await db.AuditLines.Where(l => l.AccountId == account.Id).Select(l => l.Text).ToArrayAsync());
    }
}
