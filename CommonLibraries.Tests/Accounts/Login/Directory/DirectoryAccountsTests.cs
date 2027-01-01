using System.Net;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CommonLibraries.Tests.Accounts.Login.Directory.DirectoryTestApp;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>The login of people of a directory on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class DirectoryAccountsTests(DatabaseEngine engine)
{
    private DirectoryTestApp _test = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => _test = new DirectoryTestApp(engine);

    [TearDown]
    public async Task Stop() => await _test.DisposeAsync();

    [Test]
    public async Task The_first_sign_in_creates_an_account_and_the_next_ones_find_it()
    {
        _test.Directory.Set("1", "Ada", "ada@example.com", "Ada Lovelace", ReaderByGroup);
        await using var app = await _test.StartAsync();
        var (cookie, first) = await EnterAsync(app, "ada");
        Assert.That(first.ToJsonString(), Does.Contain("\"userName\":\"Ada\",\"displayName\":\"Ada Lovelace\",\"email\":\"ada@example.com\",\"emailConfirmed\":true")
            .And.Contain("\"permissions\":[\"Public\",\"StockReader\"]"));
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));

        // A new name and address there: the person signs in with the new name, and others still know the account by the old one.
        _test.Directory.Set("1", "ada.king", "king@example.com", "Ada King", ReaderByGroup);
        var (_, later) = await EnterAsync(app, "ada.king");
        Assert.That(later["id"]!.ToString(), Is.EqualTo(first["id"]!.ToString()));
        Assert.That(later.ToJsonString(), Does.Contain("\"userName\":\"Ada\",\"displayName\":\"Ada Lovelace\",\"email\":\"king@example.com\",\"emailConfirmed\":true"));
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self +StockReader"]));
        await using var db = _test.Database.Open();
        var account = await db.Accounts.SingleAsync();
        Assert.That((account.Source, account.PasswordHash), Is.EqualTo((AccountSource.Directory, (string?)null)));
        Assert.That(account.LastDirectoryCheck, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(1)));
    }

    [Test]
    public async Task Somebody_whose_name_is_taken_gets_another_one()
    {
        _test.Directory.Set("1", "Ada", "not an address");
        _test.Directory.Set("2", "Ben van Dyk");
        await using var app = await _test.StartAsync();
        await _test.Database.AddAsync(AccountsDatabase.NewAccount("ada"), AccountsDatabase.NewAccount("ADA-2"));
        Assert.That((await EnterAsync(app, "ada")).User.ToJsonString(), Does.Contain("\"userName\":\"Ada-3\"").And.Contain("\"email\":null"));
        Assert.That((await EnterAsync(app, "ben van dyk")).User["userName"]!.ToString(), Is.EqualTo("Ben-van-Dyk"));
    }

    [Test]
    public async Task Two_first_sign_ins_of_one_person_at_once_give_one_account()
    {
        _test.Directory.Set("1", "ada", null, null, ReaderByGroup);
        await using var first = await _test.StartAsync(race: true);
        await using var second = await _test.StartAsync();
        string? other = null;
        _test.Race.Action = async () => other = (await EnterAsync(second, "ada")).User["id"]!.ToString();
        Assert.That((await EnterAsync(first, "ada")).User["id"]!.ToString(), Is.EqualTo(other));
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self +StockReader"]));
    }

    [Test]
    public async Task Many_people_with_one_name_at_once_all_get_an_account()
    {
        await using var first = await _test.StartAsync();
        await using var second = await _test.StartAsync();
        // The directory has them apart by a character that a user name here cannot have.
        string[] names = ["ada", "ada!", "ada?", "ada#", "ada+", "ada="];
        foreach (var name in names)
            _test.Directory.Set(name, name);
        var entered = await Task.WhenAll(names.Select((name, i) => EnterAsync(i % 2 == 0 ? first : second, name)));
        Assert.That(entered.Select(e => e.User["userName"]!.ToString()), Is.EquivalentTo(new[] { "ada", "ada-2", "ada-3", "ada-4", "ada-5", "ada-6" }));
    }

    [Test]
    public async Task Each_sign_in_brings_the_permissions_up_to_date()
    {
        _test.Directory.Set("1", "ada", null, null, ReaderByGroup, AdminByName);
        _test.Directory.Set("2", "ben", null, null, AdminByGroup);
        await using var app = await _test.StartAsync();
        await EnterAsync(app, "ben");
        await EnterAsync(app, "ada");
        await _test.Database.AddAsync(new AccountPermission { AccountId = await idOf("ada"), Permission = "StockReader", Source = AccountPermissionSource.Administrator });

        // Now a group makes ada an administrator and not the settings: ada has gained and lost nothing.
        _test.Directory.Set("1", "ada", null, null, AdminByGroup);
        await EnterAsync(app, "ada");
        Assert.That(await _test.PermissionsOfAsync("ada"), Is.EqualTo(["StockReader by Administrator", "SuperAdmin by Directory"]));
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self +StockReader +SuperAdmin", "Created self +SuperAdmin"]));

        _test.Directory.Set("1", "ada");
        var (cookie, user) = await EnterAsync(app, "ada");
        Assert.That(user["permissions"]!.ToJsonString(), Is.EqualTo("[\"Public\",\"StockReader\"]"));
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await _test.EventsAsync(), Does.Contain("PermissionsChanged nobody -SuperAdmin by Directory"));
    }

    [Test]
    public async Task Without_its_event_a_change_of_permissions_is_taken_back()
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync();
        await EnterAsync(app, "ada");
        _test.Directory.Set("1", "ada", null, null, ReaderByGroup);
        _test.Broken.Kind = AccountEventKind.PermissionsChanged;
        using var failed = await SignInAsync(app, "ada");
        Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(await _test.PermissionsOfAsync("ada"), Is.Empty);

        _test.Broken.Kind = null;
        await EnterAsync(app, "ada");
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self", "PermissionsChanged nobody +StockReader by Directory"]));
    }

    [Test]
    public async Task The_last_administrator_stays_one()
    {
        _test.Directory.Set("1", "ada", null, null, AdminByGroup, ReaderByGroup);
        _test.Directory.Set("2", "ben", null, null, AdminByGroup);
        await using var app = await _test.StartAsync();
        await EnterAsync(app, "ada");
        _test.Directory.Set("1", "ada");
        Assert.That((await EnterAsync(app, "ada")).User["permissions"]!.ToJsonString(), Is.EqualTo("[\"Public\",\"StockAdmin\",\"StockReader\",\"UserReader\",\"UserAdmin\",\"AuditReader\",\"SuperAdmin\"]"));
        Assert.That(_test.Log.Text, Does.Contain("it is the last one, so it stays one"));

        // Somebody who is disabled cannot take care of the application.
        await EnterAsync(app, "ben");
        await disableAsync("ben", true);
        await EnterAsync(app, "ada");
        Assert.That(await _test.PermissionsOfAsync("ada"), Is.EqualTo(["SuperAdmin by Directory"]));
        await disableAsync("ben", false);
        await EnterAsync(app, "ada");
        Assert.That(await _test.PermissionsOfAsync("ada"), Is.Empty);
    }

    [Test]
    public async Task When_two_servers_take_away_the_last_two_administrators_one_stays()
    {
        _test.Directory.Set("1", "ada", null, null, AdminByGroup);
        _test.Directory.Set("2", "ben", null, null, AdminByGroup);
        await using var first = await _test.StartAsync(race: true);
        await using var second = await _test.StartAsync();
        await EnterAsync(first, "ada");
        await EnterAsync(first, "ben");
        _test.Directory.Set("1", "ada");
        _test.Directory.Set("2", "ben");
        _test.Race.Action = () => EnterAsync(second, "ben");
        await EnterAsync(first, "ada");
        Assert.That(await _test.PermissionsOfAsync("ada"), Is.EqualTo(["SuperAdmin by Directory"]));
        Assert.That(await _test.PermissionsOfAsync("ben"), Is.Empty);
    }

    [Test]
    public async Task When_an_administrator_and_the_directory_change_the_same_account_at_once_both_count([Values] bool directoryFirst)
    {
        _test.Directory.Set("1", "ada", null, null, AdminByGroup);
        _test.Directory.Set("2", "ben", null, null, ReaderByGroup);
        await using var first = await _test.StartAsync(race: true);
        await using var second = await _test.StartAsync();
        var (adas, _) = await EnterAsync(first, "ada");
        await EnterAsync(first, "ben");
        _test.Directory.Set("2", "ben");
        await atOnceAsync(directoryFirst, first, second, app => EnterAsync(app, "ben"), async app =>
            Assert.That(await changeAsync(app, adas, "ben", "permissions", new { permissions = new[] { "AuditReader" } }), Is.EqualTo(HttpStatusCode.OK)));
        Assert.That(await _test.PermissionsOfAsync("ben"), Is.EqualTo(["AuditReader by Administrator"]));
    }

    [Test]
    public async Task When_an_administrator_and_the_directory_take_away_the_last_two_at_once_one_stays([Values] bool directoryFirst,
        [Values] bool byDisabling)
    {
        _test.Directory.Set("1", "ada", null, null, AdminByGroup);
        _test.Directory.Set("2", "ben", null, null, ReaderByGroup);
        await using var first = await _test.StartAsync(race: true);
        await using var second = await _test.StartAsync();
        var (adas, _) = await EnterAsync(first, "ada");
        await EnterAsync(first, "ben");
        Assert.That(await changeAsync(first, adas, "ben", "permissions", new { permissions = new[] { "SuperAdmin" } }), Is.EqualTo(HttpStatusCode.OK));
        _test.Directory.Set("1", "ada");
        var answer = default(HttpStatusCode);
        await atOnceAsync(directoryFirst, first, second, app => EnterAsync(app, "ada"), async app => answer = byDisabling
            ? await changeAsync(app, adas, "ben", "disabled", new { disabled = true })
            : await changeAsync(app, adas, "ben", "permissions", new { permissions = Array.Empty<string>() }));

        // Whoever comes second sees what the first one left: ada is no administrator any more, or the last one.
        Assert.That(answer, Is.EqualTo(directoryFirst ? HttpStatusCode.Forbidden : HttpStatusCode.OK));
        Assert.That(await _test.PermissionsOfAsync("ada"), Is.EqualTo(directoryFirst ? Array.Empty<string>() : ["SuperAdmin by Directory"]));
        await using var db = _test.Database.Open();
        Assert.That(await db.Accounts.AnyAsync(a => a.Disabled), Is.EqualTo(!directoryFirst && byDisabling));
    }

    [Test]
    public async Task Somebody_whose_account_is_deleted_at_this_moment_does_not_get_in()
    {
        _test.Directory.Set("1", "ada", null, null, AdminByGroup);
        _test.Directory.Set("2", "ben");
        await using var app = await _test.StartAsync(race: true);
        await EnterAsync(app, "ada");
        await EnterAsync(app, "ben");
        _test.Directory.Set("2", "ben", null, null, ReaderByGroup);
        _test.Race.Action = async () =>
        {
            await using var db = _test.Database.Open();
            await db.Accounts.Where(a => a.UserName == "ben").ExecuteDeleteAsync();
        };
        using var refused = await SignInAsync(app, "ben");
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), await refused.Content.ReadAsStringAsync());
        Assert.That(await _test.PermissionsOfAsync("ben"), Is.Empty);
    }

    [Test]
    public async Task Whoever_cannot_sign_in_does_not_learn_why()
    {
        _test.Directory.Set("1", "ada");
        _test.Directory.Set("2", "ben");
        _test.Directory.Disabled["2"] = true;
        await using var app = await _test.StartAsync();
        var answers = new List<string>();
        foreach (var name in new[] { "nobody", "ben", "ada", "ada", "ada" })
            answers.Add(await refusalAsync(name, "wrong"));
        // Now the client has to wait, also with the right password.
        answers.Add(await refusalAsync("ada", StandInDirectory.Password));
        Assert.That(answers.Distinct().Count(), Is.EqualTo(1), string.Join('\n', answers));

        async Task<string> refusalAsync(string name, string password)
        {
            using var response = await SignInAsync(app, name, password);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            return await AccountsTestApp.ErrorOfAsync(response);
        }
    }

    [Test]
    public async Task Every_refusal_takes_equally_long()
    {
        _test.Directory.Set("1", "ada");
        _test.Directory.Set("2", "ben");
        _test.Directory.Disabled["2"] = true;
        await using var app = await _test.StartAsync();
        await EnterAsync(app, "ada");
        var clock = app.Services.GetRequiredService<InstantClock>();
        // Only a wrong password needs a second connection.
        _test.Directory.Answering = answer => clock.Advance(TimeSpan.FromMilliseconds(answer == DirectoryAnswer.WrongPassword ? 300 : 40));
        // The third wrong one for ada writes that the login is blocked, and the fourth does not get to the directory.
        foreach (var name in new[] { "nobody", "ben", "ada", "ada", "ada", "ada" })
        {
            var begun = clock.Elapsed;
            Assert.That((await SignInAsync(app, name, "wrong")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(clock.Elapsed - begun, Is.EqualTo(TimeSpan.FromSeconds(1)), name);
        }
        Assert.That(await _test.EventsAsync(), Does.Contain("SignInBlocked nobody"));
    }

    [Test]
    public async Task A_refusal_that_took_longer_does_not_wait_any_more()
    {
        await using var app = await _test.StartAsync();
        var clock = app.Services.GetRequiredService<InstantClock>();
        _test.Directory.Answering = _ => clock.Advance(TimeSpan.FromSeconds(3));
        Assert.That((await SignInAsync(app, "nobody", "wrong")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(clock.Elapsed, Is.EqualTo(TimeSpan.FromSeconds(3)));
    }

    [Test]
    public async Task Too_many_wrong_passwords_from_anywhere_let_everybody_wait_and_are_told_once()
    {
        _test.Directory.Set("1", "ada");
        await using var here = await _test.StartAsync(sender: "203.0.113.7");
        await using var elsewhere = await _test.StartAsync(sender: "198.51.100.9");
        await EnterAsync(here, "ada");
        for (var i = 0; i < 2; i++)
        {
            Assert.That((await SignInAsync(here, "ada", "wrong")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That((await SignInAsync(elsewhere, "ada", "wrong")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        // Four would lock ada in many directories, so the fifth does not get there.
        foreach (var app in new[] { here, elsewhere })
            Assert.That((await SignInAsync(app, "ada")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self", "SignInBlocked nobody"]));

        _test.Clock.Ahead = TimeSpan.FromMinutes(16);
        await EnterAsync(here, "ada");
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task When_the_directory_is_away_only_passwords_that_it_may_have_count(bool mayHavePassword)
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync();
        _test.Directory.Always = new DirectoryResult(DirectoryAnswer.NoAnswer) { MayHavePassword = mayHavePassword };
        for (var i = 0; i < 3; i++)
            Assert.That((await SignInAsync(app, "ada")).StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        _test.Directory.Always = null;
        Assert.That((await SignInAsync(app, "ada")).StatusCode, Is.EqualTo(mayHavePassword ? HttpStatusCode.BadRequest : HttpStatusCode.OK));
    }

    [Test]
    public async Task While_the_setup_is_open_only_an_administrator_of_the_directory_gets_in()
    {
        _test.Directory.Set("1", "ada", null, null, ReaderByGroup);
        _test.Directory.Set("2", "ben", null, null, AdminByName);
        await using var app = await _test.StartAsync(done: false);
        using var refused = await SignInAsync(app, "ada");
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await refused.Content.ReadAsStringAsync(), Does.Contain("there is no administrator"));

        await EnterAsync(app, "ben");
        Assert.That(await _test.PermissionsOfAsync("ben"), Is.EqualTo(["SuperAdmin by Settings"]));
        await EnterAsync(app, "ada");
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self +StockReader", "FirstAdministrator self +SuperAdmin"]));
        using var setup = await app.PostAsync("api/account/setup", new { userName = "eve", password = "correct horse" });
        Assert.That(setup.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [TestCase(null, true)]
    [TestCase("ben", false)]
    public async Task Without_local_accounts_the_first_person_is_the_administrator_when_the_directory_names_none(string? named, bool isAllowed)
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync(new()
        {
            ["Local:Enabled"] = "false",
            ["OAuthSettings:Google:Enabled"] = "true",
            ["OAuthSettings:Google:AppId"] = "id",
            ["OAuthSettings:Google:AppSecret"] = "hidden",
            ["HttpSettings:PublicUrl"] = "https://app.example.com",
            ["Directory:AdminUsers:0"] = named
        }, done: false);
        using var answer = await SignInAsync(app, "ada");
        Assert.That(answer.StatusCode, Is.EqualTo(isAllowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden));
        // From an administrator, so the directory does not take it away again.
        Assert.That(await _test.PermissionsOfAsync("ada"), Is.EqualTo(isAllowed ? ["SuperAdmin by Administrator"] : Array.Empty<string>()));
    }

    [Test]
    public async Task Somebody_who_is_disabled_here_cannot_sign_in()
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync();
        await EnterAsync(app, "ada");
        await disableAsync("ada", true);
        Assert.That((await SignInAsync(app, "ada")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Somebody_who_is_disabled_here_while_signing_in_gets_no_session()
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync(race: true);
        await EnterAsync(app, "ada");
        await using var db = _test.Database.Open();
        await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.LastDirectoryCheck, (DateTime?)null));
        _test.Race.Action = disableAtTheEndAsync;
        Assert.That((await SignInAsync(app, "ada")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await db.AccountSessions.CountAsync(), Is.EqualTo(1), "the one from before");

        // The time of the check is the last thing that is saved before the session.
        async Task disableAtTheEndAsync()
        {
            if (await db.Accounts.AnyAsync(a => a.LastDirectoryCheck != null))
                await disableAsync("ada", true);
            else
                _test.Race.Action = disableAtTheEndAsync;
        }
    }

    [Test]
    public async Task Nothing_works_here_when_the_directory_is_off()
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync(new() { ["Directory:Enabled"] = "false" });
        Assert.That((await SignInAsync(app, "ada")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private async Task<Guid> idOf(string name)
    {
        await using var db = _test.Database.Open();
        return await db.Accounts.Where(a => a.UserName == name).Select(a => a.Id).SingleAsync();
    }

    /// <summary>Begins one of the two on the second server right before the other one is committed on the first. It has to wait for that.</summary>
    private async Task atOnceAsync(bool directoryFirst, WebApplication first, WebApplication second, Func<WebApplication, Task> directory,
        Func<WebApplication, Task> administrator)
    {
        var (early, other) = directoryFirst ? (directory, administrator) : (administrator, directory);
        Task? late = null;
        _test.Race.AtCommit = async () =>
        {
            late = Task.Run(() => other(second));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(late.IsCompleted, Is.False, "It has to wait, or it would decide by what is just changing.");
        };
        await early(first);
        await late!;
    }

    private async Task<HttpStatusCode> changeAsync(WebApplication app, string cookie, string userName, string what, object body)
    {
        await using var db = _test.Database.Open();
        var id = await db.Accounts.Where(a => a.UserName == userName).Select(a => a.Id).SingleAsync();
        using var answer = await app.SendJsonAsync(HttpMethod.Put, $"api/account/users/{id}/{what}", body, cookie);
        return answer.StatusCode;
    }

    private async Task disableAsync(string name, bool disabled)
    {
        await using var db = _test.Database.Open();
        await db.Accounts.Where(a => a.UserName == name).ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, disabled));
    }
}
