using System.Net;
using System.Text.Json;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.Audit;

/// <summary>What happens to accounts, in the audit. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class AccountAuditTests(DatabaseEngine engine)
{
    private const string Password = "correct horse";

    private AdministrationDatabase _database = null!;
    private TestClock _clock = null!;
    private WebApplication _app = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        (_database, _clock) = (new AdministrationDatabase(engine), new TestClock());
        _app = await AdministrationTestApp.StartAsync(_database, builder: b => b.Services.AddSingleton<TimeProvider>(_clock));
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _database.DisposeAsync();
    }

    /// <summary>When this fails, a new kind of event needs its own kind of entry in <c>AccountAudit</c>.</summary>
    [Test]
    public async Task Everything_that_can_happen_to_an_account_has_an_entry()
    {
        var actor = Guid.NewGuid();
        var accounts = Enum.GetValues<AccountEventKind>().ToDictionary(kind => kind, _ => Guid.NewGuid());
        foreach (var (kind, account) in accounts)
            await raiseAsync(new AccountEvent(kind, account) { ActorId = actor });
        Assert.That((await entriesAsync()).Select(e => (e.Kind, e.AccountId, e.ActorId, e.ActorName, e.Changes)),
            Is.EquivalentTo(accounts.Select(a => ($"Account{a.Key}", (Guid?)a.Value, (Guid?)actor, (string?)null, (string?)null))));
    }

    [Test]
    public async Task An_event_that_the_audit_does_not_know_still_has_an_entry()
    {
        var (actor, account) = (Guid.NewGuid(), Guid.NewGuid());
        await raiseAsync(new AccountEvent((AccountEventKind)999, account) { ActorId = actor, PermissionsAdded = ["AuditReader"] });
        var entry = (await entriesAsync()).Single();
        Assert.That((entry.Kind, entry.AccountId, entry.ActorId), Is.EqualTo(("AccountChanged", (Guid?)account, (Guid?)actor)));
        Assert.That(entry.Changes, Is.EqualTo("""[{"field":"Event","old":null,"new":"999"},{"field":"PermissionsAdded","old":null,"new":"AuditReader"}]"""));
    }

    /// <summary>When this fails, the event tells something new that is not in the audit yet.</summary>
    [Test]
    public void Every_part_of_an_event_is_in_the_audit() => Assert.That(typeof(AccountEvent).GetProperties().Select(p => p.Name),
        Is.EquivalentTo(["Kind", "AccountId", "ActorId", "PermissionsAdded", "PermissionsRemoved", "PermissionSource", "Provider"]));

    [Test]
    public async Task Permissions_are_there_with_who_gave_them()
    {
        await raiseAsync(new AccountEvent(AccountEventKind.PermissionsChanged, Guid.NewGuid())
        {
            PermissionsAdded = ["AuditReader", "StatusReader"],
            PermissionsRemoved = ["UserAdmin"],
            PermissionSource = AccountPermissionSource.Directory
        });
        Assert.That((await entriesAsync()).Single().Changes, Is.EqualTo("""[{"field":"PermissionsAdded","old":null,"new":"AuditReader, StatusReader"},""" +
            """{"field":"PermissionsRemoved","old":"UserAdmin","new":null},{"field":"PermissionSource","old":null,"new":"Directory"}]"""));
    }

    [TestCase(AccountEventKind.LoginLinked, "AccountLoginLinked", """[{"field":"Provider","old":null,"new":"google"}]""")]
    [TestCase(AccountEventKind.LoginUnlinked, "AccountLoginUnlinked", """[{"field":"Provider","old":"google","new":null}]""")]
    public async Task A_linked_login_is_there_with_its_provider(AccountEventKind kind, string expected, string changes)
    {
        await raiseAsync(new AccountEvent(kind, Guid.NewGuid()) { Provider = "google" });
        var entry = (await entriesAsync()).Single();
        Assert.That((entry.Kind, entry.ActorId, entry.Changes), Is.EqualTo((expected, (Guid?)null, changes)));
    }

    [Test]
    public async Task No_permission_of_a_long_list_is_missing()
    {
        string[] permissions = [.. Enumerable.Range(10, 30).Select(i => $"PermissionWithAName{i}{new string('x', i)}")];
        await raiseAsync(new AccountEvent(AccountEventKind.PermissionsChanged, Guid.NewGuid()) { PermissionsAdded = permissions });
        using var changes = JsonDocument.Parse((await entriesAsync()).Single().Changes!);
        var texts = changes.RootElement.EnumerateArray().Select(c => c.GetProperty("new").GetString()!).ToArray();
        Assert.That(texts, Has.Length.GreaterThan(1).And.All.Length.LessThanOrEqualTo(500));
        Assert.That(texts.SelectMany(t => t.Split(", ")), Is.EqualTo(permissions));
    }

    [Test]
    public async Task The_actor_is_that_of_the_event_and_not_the_user_of_the_request()
    {
        var http = _app.Services.GetRequiredService<IHttpContextAccessor>();
        http.HttpContext = new DefaultHttpContext { User = SignedInUser.PrincipalOf(Guid.NewGuid()) };
        await raiseAsync(new AccountEvent(AccountEventKind.PermissionsChanged, Guid.NewGuid()));
        http.HttpContext = null;
        Assert.That((await entriesAsync()).Single().ActorId, Is.Null);
    }

    [Test]
    public async Task A_change_that_is_taken_back_leaves_no_entry()
    {
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AdministrationTestDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            await scope.ServiceProvider.GetRequiredService<IAccountEventService>()
                .RaiseAsync(new AccountEvent(AccountEventKind.Disabled, Guid.NewGuid()), CancellationToken.None);
            await db.SaveChangesAsync();
            await transaction.RollbackAsync();
        }
        Assert.That(await entriesAsync(), Is.Empty);
    }

    [Test]
    public async Task A_setup_and_wrong_passwords_are_in_the_audit()
    {
        using var setup = await _app.PostAsync("api/account/setup", new { userName = "Zaphod", password = Password });
        Assert.That(setup.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var created = (await entriesAsync()).Single();
        Assert.That((created.Kind, created.ActorId == created.AccountId, created.Changes, created.RequestId == null), Is.EqualTo(
            ("AccountFirstAdministrator", true, """[{"field":"PermissionsAdded","old":null,"new":"SuperAdmin"}]""", false)));
        for (var i = 0; i < 12; i++)
            (await _app.PostAsync("api/account/login", new { userName = "zaphod", password = "battery staple" })).Dispose();
        var blocked = (await entriesAsync()).Single(e => e.Id != created.Id);
        Assert.That((blocked.Kind, blocked.AccountId, blocked.ActorId), Is.EqualTo(("AccountSignInBlocked", created.AccountId, (Guid?)null)));
    }

    [Test]
    public async Task A_blocked_sign_in_is_there_once_a_day_for_each_account()
    {
        var (ada, ben) = (Guid.NewGuid(), Guid.NewGuid());
        await blockAsync(ada, ada, ben);
        _clock.Ahead = TimeSpan.FromHours(23);
        await blockAsync(ada, ben);
        Assert.That((await entriesAsync()).Select(e => e.AccountId), Is.EquivalentTo([(Guid?)ada, ben]));
        _clock.Ahead = TimeSpan.FromHours(25);
        await blockAsync(ada, ada);
        // Another kind is not a blocked sign-in.
        await raiseAsync(new AccountEvent(AccountEventKind.Disabled, ben));
        await blockAsync(ben);
        Assert.That((await entriesAsync()).Where(e => e.Kind == "AccountSignInBlocked").Select(e => e.AccountId), Is.EquivalentTo([(Guid?)ada, ada, ben, ben]));

        async Task blockAsync(params Guid[] accounts)
        {
            foreach (var account in accounts)
                await raiseAsync(new AccountEvent(AccountEventKind.SignInBlocked, account));
        }
    }

    [Test]
    public async Task Nothing_has_the_name_of_an_account_that_was_deleted()
    {
        const string name = "zaphod";
        var cookie = await _app.SignInWithAsync(_database, "AuditReader");
        var account = await _database.AddAccountAsync(name);
        await raiseAsync(new AccountEvent(AccountEventKind.Created, account.Id) { ActorId = account.Id });
        Assert.That(await readAsync($"?search={name}"), Does.Contain(name));
        (await _app.SendAsync(HttpMethod.Get, $"api/administration/audit/export/csv?search={name}", cookie)).Dispose();
        await raiseAsync(new AccountEvent(AccountEventKind.Deleted, account.Id) { ActorId = account.Id });
        await using (var db = _database.Open())
            await db.Accounts.Where(a => a.Id == account.Id).ExecuteDeleteAsync();

        Assert.That(await readAsync($"?accountId={account.Id}"), Does.Contain("AccountDeleted").And.Contain($"{account.Id}").And.Not.Contain(name));
        Assert.That(await readAsync("/export/csv"), Does.Contain("AccountDeleted").And.Not.Contain(name));
        var entries = await entriesAsync();
        Assert.That(entries, Has.Length.EqualTo(4));
        foreach (var entry in entries)
        {
            Assert.That(JsonSerializer.Serialize(entry), Does.Not.Contain(name).IgnoreCase);
            Assert.That(await readAsync($"/{entry.Id}"), Does.Not.Contain(name));
        }
        Assert.That(await readAsync($"?search={name}"), Does.Contain("\"totalItemCount\":0"));

        async Task<string> readAsync(string path)
        {
            using var response = await _app.SendAsync(HttpMethod.Get, $"api/administration/audit{path}", cookie);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            return await response.Content.ReadAsStringAsync();
        }
    }

    /// <summary>As the accounts do it: the listener adds the entry, and the save of the change saves it.</summary>
    private async Task raiseAsync(AccountEvent accountEvent)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAccountEventService>().RaiseAsync(accountEvent, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<AdministrationTestDbContext>().SaveChangesAsync();
    }

    private async Task<AuditEntry[]> entriesAsync()
    {
        await using var db = _database.Open();
        return await db.AuditEntries.Where(e => e.Kind != nameof(AdministrationAuditKind.ApplicationStarted)).ToArrayAsync();
    }
}
