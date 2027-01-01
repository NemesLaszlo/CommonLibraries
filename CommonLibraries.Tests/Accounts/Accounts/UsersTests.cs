using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Accounts;

/// <summary>What administrators see and do on the page of the users, on each engine. The others than SQLite run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class UsersTests(DatabaseEngine engine)
{
    private const string Password = "correct horse";
    private const string SuperAdmin = "SuperAdmin";

    private AccountsDatabase _database = null!;
    private BeforeTransaction _race = null!;
    private BrokenAudit _broken = null!;
    private WebApplication _app = null!;
    private WebApplication _other = null!;
    private Account _ada = null!;
    private string _adas = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        (_database, _race, _broken) = (new AccountsDatabase(engine), new BeforeTransaction(), new BrokenAudit());
        _app = await start(b => b.Services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(_race)));
        _other = await start(_ => { });
        _ada = await addAsync("ada", SuperAdmin);
        _adas = await _app.SignInAsync(_ada.Id);

        Task<WebApplication> start(Action<WebApplicationBuilder> more) => AccountsTestApp.StartAsync(_database, sender: "203.0.113.7", builder: b =>
        {
            b.Services.AddSingleton(_broken);
            b.Services.AddScoped<IAccountEvents, TestAudit>();
            more(b);
        });
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _other.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Test]
    public async Task The_list_has_what_the_page_shows()
    {
        var ben = AccountsDatabase.NewAccount("ben", ComparisonForm.Of("Ben@example.com"), ComparisonForm.Of("Ben@example.com"));
        (ben.Email, ben.DisplayName, ben.Source, ben.Disabled) = ("Ben@example.com", "Benedict", AccountSource.Directory, true);
        await _database.AddAsync(ben,
            new AccountPermission { AccountId = ben.Id, Permission = "StockReader" },
            new AccountPermission { AccountId = ben.Id, Permission = "Librarian" },
            new AccountPermission { AccountId = ben.Id, Permission = "UserAdmin", Source = AccountPermissionSource.Directory },
            new AccountPermission { AccountId = ben.Id, Permission = "AuditReader", Source = AccountPermissionSource.Settings },
            new AccountLogin { AccountId = ben.Id, Provider = "okta", Issuer = "i", Subject = "s", IdentityKey = "1" },
            new AccountLogin { AccountId = ben.Id, Provider = "directory", Issuer = "i", Subject = "s", IdentityKey = "2" });
        Assert.That(await readAsync("users?offset=1"), Is.EqualTo($$"""
            {"offset":1,"count":50,"totalItemCount":2,"items":[{"id":"{{ben.Id}}",
            "userName":"ben","displayName":"Benedict","email":"Ben@example.com","emailConfirmed":true,"source":"Directory",
            "permissions":["StockReader"],"permissionsFromDirectory":["UserAdmin","AuditReader"],"disabled":true,
            "created":"2026-05-01T12:00:00Z","logins":["directory","okta"]}]}
            """.ReplaceLineEndings("")));
    }

    [TestCase("search=BEN", "ben benita")]
    [TestCase("search=ovela", "ada", Description = "the display name")]
    [TestCase("search=Example.COM", "ben", Description = "the address")]
    [TestCase("search=%20jos%C3%89%20", "jos\u00e9")]
    [TestCase("search=%25", "")]
    [TestCase("search=_", "")]
    [TestCase("orderBy=Created&orderByAsc=false", "jos\u00e9 benita ben ada")]
    [TestCase("count=2", "ada ben")]
    [TestCase("count=2&offset=2", "benita jos\u00e9")]
    public async Task The_list_can_be_searched_ordered_and_read_in_pages(string query, string expected)
    {
        await using (var db = _database.Open())
            await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.DisplayName, "Ada Lovelace"));
        var people = new[] { "ben", "benita", "jos\u00e9" }.Select((name, i) =>
        {
            var account = AccountsDatabase.NewAccount(name);
            account.Created = account.Created.AddDays(i + 1);
            account.Email = name == "ben" ? "b@example.com" : null;
            return account;
        });
        await _database.AddAsync([.. people]);
        var page = JsonNode.Parse(await readAsync($"users?{query}"))!;
        Assert.That(string.Join(' ', page["items"]!.AsArray().Select(u => (string)u!["userName"]!)), Is.EqualTo(expected));
    }

    [Test]
    public async Task Letters_with_accents_are_found_in_each_field([Values(nameof(Account.UserName), nameof(Account.DisplayName),
        nameof(Account.Email))] string field, [Values("JOS\u00c9", "\u00c9va")] string search)
    {
        var ben = AccountsDatabase.NewAccount("ben");
        typeof(Account).GetProperty(field)!.SetValue(ben, "\u00c9va-jos\u00e9");
        await _database.AddAsync(ben);
        var page = JsonNode.Parse(await readAsync($"users?search={Uri.EscapeDataString(search)}"))!;
        Assert.That(page["items"]!.AsArray().Select(u => (Guid)u!["id"]!), Is.EqualTo([ben.Id]));
    }

    [TestCase("count=0")]
    [TestCase("count=201")]
    [TestCase("offset=-1")]
    [TestCase("orderBy=PasswordHash")]
    [TestCase("search=%00")]
    public async Task A_query_that_does_not_fit_is_refused(string query) =>
        Assert.That(await _app.StatusOfAsync($"api/account/users?{query}", _adas), Is.EqualTo(HttpStatusCode.BadRequest));

    [Test]
    public async Task New_permissions_replace_the_old_ones_and_count_at_once()
    {
        var ben = await addAsync("ben", "UserReader");
        var bens = await _other.SignInAsync(ben.Id);
        Assert.That(await _other.StatusOfAsync("test/needs/AuditReader", bens), Is.EqualTo(HttpStatusCode.Forbidden));

        using var changed = await _app.SendJsonAsync(HttpMethod.Put, $"api/account/users/{ben.Id}/permissions",
            new { permissions = new[] { "Public", "stockreader", "StockAdmin", "StockAdmin" } }, _adas);
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await changed.Content.ReadFromJsonAsync<JsonObject>())!["permissions"]!.ToJsonString(), Is.EqualTo("""["StockAdmin"]"""),
            "StockReader is included");
        Assert.That(await permissionsOfAsync(ben), Is.EqualTo(["StockAdmin"]));
        Assert.That(await _other.StatusOfAsync("test/needs/AuditReader", bens), Is.EqualTo(HttpStatusCode.OK));

        Assert.That(await setPermissionsAsync(ben, _adas, "StockAdmin"), Is.EqualTo(HttpStatusCode.OK), "nothing changes, so there is no event");
        Assert.That(await setPermissionsAsync(ben, _adas, "Public"), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await permissionsOfAsync(ben), Is.Empty, "everybody has Public without a row");
        Assert.That(await _other.StatusOfAsync("test/needs/AuditReader", bens), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await eventsAsync(), Is.EqualTo(["PermissionsChanged other [StockAdmin] -[UserReader]", "PermissionsChanged other [] -[StockAdmin]"]));
    }

    [Test]
    public async Task What_the_directory_gives_stays_and_is_no_change()
    {
        var ben = await addAsync("ben", "AuditReader");
        await _database.AddAsync(new AccountPermission { AccountId = ben.Id, Permission = "AuditReader", Source = AccountPermissionSource.Directory },
            new AccountPermission { AccountId = ben.Id, Permission = "StockReader", Source = AccountPermissionSource.Settings });
        Assert.That(await setPermissionsAsync(ben, _adas, "StockReader"), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await permissionsOfAsync(ben), Is.EqualTo(["AuditReader", "StockReader", "StockReader"]));
        Assert.That(await eventsAsync(), Is.Empty);
    }

    [TestCase("""{"permissions":["Librarian"]}""")]
    [TestCase("""{"permissions":[null]}""")]
    [TestCase("""{"permissions":null}""")]
    [TestCase("{}")]
    public async Task A_list_that_cannot_be_stored_changes_nothing(string body)
    {
        var ben = await addAsync("ben", "AuditReader");
        using var refused = await _app.SendJsonAsync(HttpMethod.Put, $"api/account/users/{ben.Id}/permissions", body, _adas);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var empty = await _app.SendJsonAsync(HttpMethod.Put, $"api/account/users/{ben.Id}/disabled", "{}", _adas);
        Assert.That(empty.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await permissionsOfAsync(ben), Is.EqualTo(["AuditReader"]));
    }

    [Test]
    public async Task A_disabled_user_is_out_everywhere_until_an_administrator_enables_the_account()
    {
        var ben = await addAsync("ben");
        var bens = await _app.SignInAsync(ben.Id);
        var link = await linkForAsync(ben);
        for (var i = 0; i < 2; i++)
            Assert.That(await setDisabledAsync(ben, true, _adas), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await _app.StatusOfAsync("test/member", bens), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await signInAsync("ben", Password), Is.EqualTo(HttpStatusCode.Forbidden));

        Assert.That(await setDisabledAsync(ben, false, _adas), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await _app.StatusOfAsync("test/member", bens), Is.EqualTo(HttpStatusCode.Unauthorized), "the old session does not come back");
        Assert.That(await resetAsync(link), Is.EqualTo(HttpStatusCode.BadRequest), "and neither does a link");
        Assert.That(await signInAsync("ben", Password), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await eventsAsync(), Is.EqualTo(["Disabled other []", "Enabled other []", "PasswordResetByAdministrator other []"]));
    }

    [Test]
    public async Task A_link_from_an_administrator_sets_a_password_and_proves_no_address()
    {
        var ben = AccountsDatabase.NewAccount("ben", ComparisonForm.Of("ben@example.com"));
        (ben.Email, ben.PasswordHash) = ("ben@example.com", Passwords.Hash(Password));
        await _database.AddAsync(ben);
        var link = await linkForAsync(ben);
        Assert.That(link, Does.StartWith("http://localhost/reset-password?token="));
        Assert.That(await resetAsync(link), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await resetAsync(link), Is.EqualTo(HttpStatusCode.BadRequest), "works once");
        Assert.That(await signInAsync("ben", "battery staple"), Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.Where(a => a.Id == ben.Id).Select(a => a.ReservedEmailKey).SingleAsync(), Is.Null);
        Assert.That(await eventsAsync(), Is.EqualTo(["PasswordResetByAdministrator other []"]));
    }

    [Test]
    public async Task There_is_no_link_for_somebody_who_signs_in_elsewhere()
    {
        var ben = AccountsDatabase.NewAccount("ben");
        ben.Source = AccountSource.OAuth;
        await _database.AddAsync(ben);
        Assert.That(await askForLinkAsync(ben.Id, _adas), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await askForLinkAsync(Guid.NewGuid(), _adas), Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Whoever_manages_users_cannot_touch_those_who_hold_more()
    {
        var (eve, ben, joe) = (await addAsync("eve", "UserAdmin"), await addAsync("ben"), await addAsync("joe", "StockReader"));
        var (eves, joes) = (await _app.SignInAsync(eve.Id), await _app.SignInAsync(joe.Id));
        Assert.That(await setDisabledAsync(ben, true, eves), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await askForLinkAsync(ben.Id, eves), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await setPermissionsAsync(ben, eves, "StockReader"), Is.EqualTo(HttpStatusCode.Forbidden));
        foreach (var somebody in new[] { joe, eve, _ada })
        {
            Assert.That(await setDisabledAsync(somebody, true, eves), Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await askForLinkAsync(somebody.Id, eves), Is.EqualTo(HttpStatusCode.Forbidden));
        }
        Assert.That(await _app.StatusOfAsync("api/account/users", joes), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await setDisabledAsync(joe, true, _adas), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_link_from_before_does_not_open_an_account_that_has_got_a_permission()
    {
        var (eve, ben) = (await addAsync("eve", "UserAdmin"), await addAsync("ben"));
        var link = await linkForAsync(ben, await _app.SignInAsync(eve.Id));
        Assert.That(await setPermissionsAsync(ben, _adas), Is.EqualTo(HttpStatusCode.OK), "nothing new, so the link stays");
        await using var db = _database.Open();
        Assert.That(await db.AccountTokens.CountAsync(t => t.Used == null), Is.EqualTo(1));

        Assert.That(await setPermissionsAsync(ben, _adas, SuperAdmin), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await resetAsync(link), Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await signInAsync("ben", Password), Is.EqualTo(HttpStatusCode.OK), "with the password from before");
        // The administrator can hand over a new one.
        Assert.That(await resetAsync(await linkForAsync(ben)), Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task A_link_in_an_email_works_also_after_a_new_permission()
    {
        var ben = await addAsync("ben");
        await _database.AddAsync(new AccountToken
        {
            Hash = Sha256Hex.Of("sent"),
            Purpose = AccountTokenPurpose.ResetPassword,
            AccountId = ben.Id,
            EmailKey = ComparisonForm.Of("ben@example.com"),
            Ends = DateTime.UtcNow.AddHours(1)
        });
        Assert.That(await setPermissionsAsync(ben, _adas, "StockReader"), Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        Assert.That(await db.AccountTokens.Select(t => t.Used).SingleAsync(), Is.Null, "only the owner of the mailbox has it");
    }

    [Test]
    public async Task A_permission_that_this_version_does_not_know_protects_too()
    {
        var (eve, ben) = (await addAsync("eve", "UserAdmin"), await addAsync("ben", "Librarian"));
        var eves = await _app.SignInAsync(eve.Id);
        Assert.That(await askForLinkAsync(ben.Id, eves), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await askForLinkAsync(ben.Id, _adas), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Somebody_who_gets_more_at_this_moment_is_protected_too()
    {
        var (eve, ben) = (await addAsync("eve", "UserAdmin"), await addAsync("ben"));
        var eves = await _app.SignInAsync(eve.Id);
        _race.Action = async () => Assert.That(await setPermissionsAsync(ben, _adas, _other, SuperAdmin), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await askForLinkAsync(ben.Id, eves), Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task An_administrator_who_is_none_any_more_changes_nothing([Values] bool disabled)
    {
        var (ben, eve) = (await addAsync("ben", SuperAdmin), await addAsync("eve", SuperAdmin));
        var bens = await _other.SignInAsync(ben.Id);
        _race.Action = async () => Assert.That(disabled ? await setDisabledAsync(_ada, true, bens, _other) : await setPermissionsAsync(_ada, bens, _other),
            Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await setPermissionsAsync(eve, _adas), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await permissionsOfAsync(eve), Is.EqualTo([SuperAdmin]));
    }

    [Test]
    public async Task The_last_administrator_stays_one()
    {
        var ben = await addAsync("ben", SuperAdmin);
        Assert.That(await setDisabledAsync(ben, true, _adas), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await setPermissionsAsync(_ada, _adas, "UserAdmin"), Is.EqualTo(HttpStatusCode.Conflict), "the other one is disabled");
        Assert.That(await setDisabledAsync(_ada, true, _adas), Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await permissionsOfAsync(_ada), Is.EqualTo([SuperAdmin]));

        Assert.That(await setDisabledAsync(ben, false, _adas), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await setPermissionsAsync(_ada, _adas, "UserAdmin"), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await permissionsOfAsync(_ada), Is.EqualTo(["UserAdmin"]));
    }

    [Test]
    public async Task An_administrator_of_the_directory_does_not_need_the_permission_twice()
    {
        await _database.AddAsync(new AccountPermission { AccountId = _ada.Id, Permission = SuperAdmin, Source = AccountPermissionSource.Directory });
        Assert.That(await setPermissionsAsync(_ada, _adas), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await permissionsOfAsync(_ada), Is.EqualTo([SuperAdmin]));
        Assert.That(await setDisabledAsync(_ada, true, _adas), Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Of_two_administrators_who_remove_each_other_at_once_one_stays([Values] bool byDisabling)
    {
        var ben = await addAsync("ben", SuperAdmin);
        var bens = await _other.SignInAsync(ben.Id);
        Task<HttpStatusCode>? late = null;
        _race.AtCommit = async () =>
        {
            late = Task.Run(() => remove(_ada, bens, _other));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(late.IsCompleted, Is.False, "It has to wait, or it would count an administrator who is just going.");
        };
        Assert.That(await remove(ben, _adas, _app), Is.EqualTo(HttpStatusCode.OK));
        // Some engines let it read its session before the commit, others make it wait.
        Assert.That(await late!, Is.AnyOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized));
        Assert.That(await permissionsOfAsync(_ada), Is.EqualTo([SuperAdmin]));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.Where(a => a.Id == _ada.Id).Select(a => a.Disabled).SingleAsync(), Is.False);

        Task<HttpStatusCode> remove(Account account, string cookie, WebApplication app) =>
            byDisabling ? setDisabledAsync(account, true, cookie, app) : setPermissionsAsync(account, cookie, app);
    }

    [TestCase(AccountEventKind.PermissionsChanged)]
    [TestCase(AccountEventKind.Disabled)]
    [TestCase(AccountEventKind.PasswordResetByAdministrator)]
    public async Task Nothing_changes_when_the_audit_cannot_be_written(AccountEventKind kind)
    {
        var ben = await addAsync("ben");
        _broken.Kind = kind;
        Assert.That(kind switch
        {
            AccountEventKind.PermissionsChanged => await setPermissionsAsync(ben, _adas, "StockReader"),
            AccountEventKind.Disabled => await setDisabledAsync(ben, true, _adas),
            _ => await askForLinkAsync(ben.Id, _adas)
        }, Is.EqualTo(HttpStatusCode.InternalServerError));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.AnyAsync(a => a.Disabled), Is.False);
        Assert.That(await db.AccountTokens.AnyAsync(), Is.False);
        Assert.That(await permissionsOfAsync(ben), Is.Empty);
    }

    private async Task<Account> addAsync(string name, params string[] permissions)
    {
        var account = AccountsDatabase.NewAccount(name);
        account.PasswordHash = Passwords.Hash(Password);
        await _database.AddAsync([account, .. permissions.Select(p => new AccountPermission { AccountId = account.Id, Permission = p })]);
        return account;
    }

    private async Task<string> readAsync(string path)
    {
        using var answer = await _app.SendAsync(HttpMethod.Get, $"api/account/{path}", _adas);
        Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return await answer.Content.ReadAsStringAsync();
    }

    private Task<HttpStatusCode> setPermissionsAsync(Account account, string cookie, params string[] permissions) =>
        setPermissionsAsync(account, cookie, _app, permissions);

    private static async Task<HttpStatusCode> setPermissionsAsync(Account account, string cookie, WebApplication app, params string[] permissions)
    {
        using var answer = await app.SendJsonAsync(HttpMethod.Put, $"api/account/users/{account.Id}/permissions", new { permissions }, cookie);
        return answer.StatusCode;
    }

    private async Task<HttpStatusCode> setDisabledAsync(Account account, bool disabled, string cookie, WebApplication? app = null)
    {
        using var answer = await (app ?? _app).SendJsonAsync(HttpMethod.Put, $"api/account/users/{account.Id}/disabled", new { disabled }, cookie);
        return answer.StatusCode;
    }

    private async Task<HttpStatusCode> askForLinkAsync(Guid accountId, string cookie)
    {
        using var answer = await _app.SendAsync(HttpMethod.Post, $"api/account/users/{accountId}/reset-link", cookie);
        return answer.StatusCode;
    }

    private async Task<string> linkForAsync(Account account, string? cookie = null)
    {
        using var answer = await _app.SendAsync(HttpMethod.Post, $"api/account/users/{account.Id}/reset-link", cookie ?? _adas);
        return (string)(await answer.Content.ReadFromJsonAsync<JsonObject>())!["link"]!;
    }

    private async Task<HttpStatusCode> resetAsync(string link)
    {
        using var answer = await _app.PostAsync("api/account/password/reset", new { token = link.Split('=')[1], newPassword = "battery staple" });
        return answer.StatusCode;
    }

    private async Task<HttpStatusCode> signInAsync(string userName, string password)
    {
        using var answer = await _app.PostAsync("api/account/login", new { userName, password });
        return answer.StatusCode;
    }

    private async Task<string[]> permissionsOfAsync(Account account)
    {
        await using var db = _database.Open();
        return await db.AccountPermissions.Where(p => p.AccountId == account.Id).Select(p => p.Permission).OrderBy(p => p).ToArrayAsync();
    }

    private async Task<string[]> eventsAsync()
    {
        await using var db = _database.Open();
        return [.. (await db.Members.Select(m => m.City).ToArrayAsync()).Order(StringComparer.Ordinal)];
    }
}
