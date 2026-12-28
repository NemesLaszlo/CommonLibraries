using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.Audit;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.Audit;

public class AuditServiceTests
{
    public enum ShopKind
    {
        OrderPaid,
        OrderShipped
    }

    private enum StrangeKind
    {
        Something
    }

    private AdministrationDatabase _database = null!;
    private WebApplication _app = null!;
    private AsyncServiceScope _scope;

    // The scope has one of each, and disposes them.
    private AdministrationTestDbContext tracked => _scope.ServiceProvider.GetRequiredService<AdministrationTestDbContext>();

    private IAuditService audit => _scope.ServiceProvider.GetRequiredService<IAuditService>();

    [SetUp]
    public async Task Start()
    {
        _database = new AdministrationDatabase();
        _app = await AdministrationTestApp.StartAsync(_database, new() { ["Administration:ServerName"] = "web-1" },
            administration: a => a.AddAuditKinds<ShopKind>(), use: app => app.MapPost("/test/ship", async (IAuditService service, AdministrationTestDbContext db) =>
            {
                service.Add(ShopKind.OrderShipped, target: "Order 10042");
                await db.SaveChangesAsync();
            }));
        _scope = _app.Services.CreateAsyncScope();
    }

    [TearDown]
    public async Task Stop()
    {
        await _scope.DisposeAsync();
        await _app.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Test]
    public async Task An_entry_is_saved_with_the_change()
    {
        var before = DateTime.UtcNow;
        var ada = AccountsDatabase.NewAccount("ada");
        tracked.Add(ada);
        audit.Add(AdministrationAuditKind.AccountCreated, ada.Id, "Shop 1", [new AuditChange("Price", 1200, 1500)], AuditActor.Named("Stripe"));
        Assert.That(await entriesAsync(), Is.Empty, "nothing is saved yet");
        await tracked.SaveChangesAsync();
        var entry = (await entriesAsync()).Single();
        Assert.That((entry.Kind, entry.AccountId, entry.Target, entry.Changes, entry.ActorName, entry.ActorId, entry.Server, entry.RequestId), Is.EqualTo(
            ("AccountCreated", (Guid?)ada.Id, "Shop 1", """[{"field":"Price","old":1200,"new":1500}]""", "Stripe", (Guid?)null, "web-1", (string?)null)));
        Assert.That(entry.At, Is.InRange(before, DateTime.UtcNow));
    }

    [Test]
    public async Task An_entry_is_gone_when_the_change_is_taken_back()
    {
        await using (var transaction = await tracked.Database.BeginTransactionAsync())
        {
            audit.Add(ShopKind.OrderPaid);
            await tracked.SaveChangesAsync();
            await transaction.RollbackAsync();
        }
        Assert.That(await entriesAsync(), Is.Empty);
        // The same name twice is refused by the database, and takes the entry along.
        tracked.ChangeTracker.Clear();
        tracked.AddRange(AccountsDatabase.NewAccount("ada"), AccountsDatabase.NewAccount("ada"));
        audit.Add(ShopKind.OrderPaid);
        Assert.That(async () => await tracked.SaveChangesAsync(), Throws.InstanceOf<DbUpdateException>());
        Assert.That(await entriesAsync(), Is.Empty);
    }

    [Test]
    public async Task In_a_request_the_actor_is_the_signed_in_user()
    {
        var ada = await _database.AddAccountAsync("ada");
        (await _app.PostAsync("test/ship", new { }, await _app.SignInAsync(ada.Id))).Dispose();
        (await _app.PostAsync("test/ship", new { })).Dispose();
        var entries = await entriesAsync();
        Assert.That(entries.Select(e => e.ActorId), Is.EquivalentTo([(Guid?)ada.Id, null]));
        Assert.That(entries.Select(e => e.RequestId), Is.All.Not.Empty);
        Assert.That(entries.Select(e => e.ActorName), Is.All.Null);
    }

    [Test]
    public async Task The_named_actor_wins_over_the_request()
    {
        var (ada, ben) = (Guid.NewGuid(), Guid.NewGuid());
        var http = _app.Services.GetRequiredService<IHttpContextAccessor>();
        http.HttpContext = new DefaultHttpContext { User = SignedInUser.PrincipalOf(ada), TraceIdentifier = new string('r', 70) };
        audit.Add(ShopKind.OrderPaid);
        audit.Add(ShopKind.OrderPaid, actor: AuditActor.Nobody);
        audit.Add(ShopKind.OrderPaid, actor: AuditActor.Account(ben));
        http.HttpContext = null;
        await tracked.SaveChangesAsync();
        var entries = await entriesAsync();
        Assert.That(entries.Select(e => e.ActorId), Is.EquivalentTo([(Guid?)ada, null, ben]));
        Assert.That(entries.Select(e => e.RequestId!.Length), Is.All.EqualTo(64));
    }

    [Test]
    public void A_kind_has_to_be_registered()
    {
        Assert.That(() => audit.Add(StrangeKind.Something), Throws.ArgumentException.With.Message.Contains("AddAuditKinds<StrangeKind>()"));
        Assert.That(() => audit.Add((ShopKind)9), Throws.ArgumentException);
        Assert.That(tracked.ChangeTracker.Entries(), Is.Empty);
    }

    [Test]
    public async Task Texts_are_cut_to_their_columns_and_cannot_begin_a_new_line()
    {
        audit.Add(ShopKind.OrderPaid, target: new string('t', 300), actor: AuditActor.Named(new string('n', 300)));
        // A character of two parts at the end of the column.
        audit.Add(ShopKind.OrderShipped, target: new string('t', 199) + "\U0001F600", actor: AuditActor.Named("two\nlines"));
        await tracked.SaveChangesAsync();
        var entries = (await entriesAsync()).ToDictionary(e => e.Kind);
        Assert.That((entries["OrderPaid"].Target!.Length, entries["OrderPaid"].ActorName!.Length), Is.EqualTo((200, 100)));
        Assert.That(entries["OrderShipped"].Target, Is.EqualTo(new string('t', 199)));
        Assert.That(entries["OrderShipped"].ActorName, Is.EqualTo("two%0Alines"));
    }

    [Test]
    public async Task Only_named_fields_that_changed_are_changes()
    {
        var ada = await changedAccountAsync();
        var changes = audit.ChangesOf(ada, [nameof(Account.DisplayName), nameof(Account.Disabled), nameof(Account.UserName)]);
        Assert.That(changes, Is.EqualTo([new AuditChange("DisplayName", "ada", "Ada"), new AuditChange("Disabled", false, true)]));
        await tracked.SaveChangesAsync();
        Assert.That(audit.ChangesOf(ada, [nameof(Account.DisplayName)]), Is.Empty, "after the save, the new value is the old one");
    }

    [Test]
    public async Task A_field_can_come_without_its_values()
    {
        var ada = await changedAccountAsync();
        var changes = audit.ChangesOf(ada, [nameof(Account.Disabled), nameof(Account.Email)], [nameof(Account.Email), nameof(Account.UserName)]);
        Assert.That(changes, Is.EqualTo([new AuditChange("Disabled", false, true), AuditChange.WithoutValues("Email")]));
        Assert.That(AuditChanges.ToJson(changes), Is.EqualTo("""[{"field":"Disabled","old":false,"new":true},{"field":"Email"}]"""));
    }

    [Test]
    public async Task New_and_deleted_rows_have_values_on_one_side()
    {
        var ada = AccountsDatabase.NewAccount("ada");
        tracked.Add(ada);
        Assert.That(audit.ChangesOf(ada, ["UserName", "Email"]), Is.EqualTo([new AuditChange("UserName", null, "ada")]));
        await tracked.SaveChangesAsync();
        tracked.Remove(ada);
        Assert.That(audit.ChangesOf(ada, ["UserName", "Email"]), Is.EqualTo([new AuditChange("UserName", "ada", null)]));
    }

    [Test]
    public async Task Mistakes_of_the_caller_have_a_sentence()
    {
        Assert.That(() => audit.ChangesOf(new Account(), ["UserName"]), Throws.ArgumentException.With.Message.Contains("does not track this Account"));
        var ada = await changedAccountAsync();
        Assert.That(() => audit.ChangesOf(ada, ["Nothing"]), Throws.InvalidOperationException.With.Message.Contains("Nothing"));
        Assert.That(() => audit.Add(ShopKind.OrderPaid, changes: [new AuditChange("Tags", null, new[] { "a" })]),
            Throws.ArgumentException.With.Message.Contains("the field Tags"));
        Assert.That(() => AuditActor.Named(" "), Throws.ArgumentException);
    }

    private async Task<Account> changedAccountAsync()
    {
        var id = (await _database.AddAccountAsync("ada")).Id;
        var ada = await tracked.Accounts.SingleAsync(a => a.Id == id);
        (ada.DisplayName, ada.Disabled, ada.Email) = ("Ada", true, "ada@example.com");
        return ada;
    }

    private async Task<AuditEntry[]> entriesAsync()
    {
        await using var db = _database.Open();
        return await db.AuditEntries.Where(e => e.Kind != nameof(AdministrationAuditKind.ApplicationStarted)).ToArrayAsync();
    }
}
