using System.Net;
using System.Text.Json;
using CommonLibraries.Accounts.Jobs;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Models.Sessions;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.Tests.Accounts.Sessions;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonLibraries.Tests.Accounts.Database;

/// <summary>The tables on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class AccountTablesTests(DatabaseEngine engine)
{
    /// <summary>Does something else once, right before rows of a type are saved.</summary>
    private sealed class Before<TEntity>(Func<Task> action) : SaveChangesInterceptor
    {
        private Func<Task>? _action = action;

        public bool HasRun => _action == null;

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            run(eventData).GetAwaiter().GetResult();
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await run(eventData);
            return result;
        }

        private async Task run(DbContextEventData eventData)
        {
            if (_action is not { } once || !eventData.Context!.ChangeTracker.Entries().Any(e => e.Entity is TEntity))
                return;
            _action = null;
            await once();
        }
    }

    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private AccountsDatabase _database = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => _database = new AccountsDatabase(engine);

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task Several_servers_can_start_on_an_empty_database()
    {
        // SQLite is for one server, and gets no lock for the migration.
        var servers = engine == DatabaseEngine.Sqlite ? 1 : 4;
        await Task.WhenAll(Enumerable.Range(0, servers).Select(_ => Task.Run(async () =>
        {
            await using (var db = _database.Open())
                await db.Database.MigrateWithLockAsync(NullLogger.Instance);
            await using var app = await AccountsTestApp.StartAsync(_database);
            await app.Services.InitializeAccountsAsync();
        })));
        await using var migrated = _database.Open();
        Assert.That((await migrated.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(1));
        await assertOneOfEach();
    }

    [Test]
    public Task Another_server_can_be_faster_with_the_row_of_the_administrators() => anotherServerIsFasterWith<AccountState>();

    [Test]
    public Task Another_server_can_be_faster_with_the_first_key() => anotherServerIsFasterWith<AccountProtectionKey>();

    [TestCase("jose", "jos\u00e9", false)]
    [TestCase("strasse", "stra\u00dfe", false)]
    [TestCase("anna", "anna ", true)]
    [TestCase("Anna", "aNNA", true)]
    [TestCase("jos\u00e9", "JOSE\u0301", true)]
    public async Task Names_are_the_same_on_every_engine(string first, string second, bool same)
    {
        await _database.MigrateAsync();
        await _database.AddAccountAsync(first);
        if (same)
            await assertTaken(AccountsDatabase.NewAccount(second));
        else
            await _database.AddAccountAsync(second);
        await using var db = _database.Open();
        var key = ComparisonForm.Of(second);
        Assert.That((await db.Accounts.SingleAsync(a => a.UserNameKey == key)).UserName, Is.EqualTo(same ? first : second));
    }

    [Test]
    public async Task Only_a_confirmed_address_is_reserved()
    {
        await _database.MigrateAsync();
        var key = ComparisonForm.Of("ada@example.com");
        await _database.AddAsync(AccountsDatabase.NewAccount("one", key), AccountsDatabase.NewAccount("two", key), AccountsDatabase.NewAccount("three", key, key));
        await assertTaken(AccountsDatabase.NewAccount("four", key, key));
    }

    [Test]
    public async Task An_external_user_has_one_account_and_an_account_one_login_of_each_provider()
    {
        await _database.MigrateAsync();
        var (ada, ben) = (await _database.AddAccountAsync("ada"), await _database.AddAccountAsync("ben"));
        // Some databases take these two for the same.
        await _database.AddAsync(login(ada, "google", "abc"), login(ben, "google", "ABC"), login(ada, "microsoft", "abc"));
        await assertTaken(login(ben, "microsoft", "abc"), "the user belongs to ada");
        await assertTaken(login(ada, "google", "other"), "ada has a login of this provider");
    }

    [Test]
    public async Task Times_are_read_as_UTC()
    {
        await _database.MigrateAsync();
        var saved = AccountsDatabase.NewAccount("ada");
        (saved.Created, saved.LastDirectoryCheck) = (noon, noon);
        await _database.AddAsync(saved, new AccountState { Name = "one", Changed = noon });
        await using var db = _database.Open();
        var account = await db.Accounts.SingleAsync();
        var times = new[] { account.Created, account.LastDirectoryCheck!.Value, (await db.AccountStates.SingleAsync()).Changed };
        Assert.That(times.Select(t => (t, t.Kind)), Is.All.EqualTo((noon, DateTimeKind.Utc)));
        Assert.That(await db.AccountStates.CountAsync(s => s.Changed <= noon), Is.EqualTo(1));
    }

    [Test]
    public async Task Everything_of_an_account_goes_away_with_it()
    {
        await _database.MigrateAsync();
        await _database.AddAsync(oneRowOfEach());
        await using var db = _database.Open();
        await db.Accounts.ExecuteDeleteAsync();
        int[] left =
        [
            await db.AccountLogins.CountAsync(), await db.AccountPermissions.CountAsync(), await db.AccountSessions.CountAsync(),
            await db.AccountTokens.CountAsync(), await db.Members.CountAsync()
        ];
        Assert.That(left, Is.All.Zero);
        Assert.That(await db.AccountProtectionKeys.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Sessions_work_on_every_engine()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, new() { ["SessionCheckInterval"] = "00:00:01" });
        var ada = await _database.AddAccountAsync("ada", "SuperAdmin");
        var old = await app.SignInAsync(ada.Id);
        var cookie = await app.SignInAsync(ada.Id, old);
        Assert.That(await app.StatusOfAsync("test/admin", old), Is.EqualTo(HttpStatusCode.Unauthorized));
        await using var db = _database.Open();
        var longAgo = DateTime.UtcNow.AddMinutes(-6);
        await db.AccountSessions.Where(s => s.Revoked != null).ExecuteDeleteAsync();
        await db.AccountSessions.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastSeen, longAgo).SetProperty(s => s.Ends, longAgo.AddDays(1)));
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.OK));
        var used = await db.AccountSessions.AsNoTracking().SingleAsync();
        Assert.That(used.LastSeen, Is.GreaterThan(longAgo.AddMinutes(5)));
        Assert.That(used.Ends, Is.EqualTo(used.LastSeen.AddDays(14)).Within(1).Seconds);
        (await app.SendAsync(HttpMethod.Delete, "api/account/sessions", cookie)).Dispose();
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task All_servers_can_clean_up_at_once()
    {
        await _database.MigrateAsync();
        await _database.AddAsync(SessionTests.RowsToCleanUp((await _database.AddAccountAsync()).Id));
        await using var app = await AccountsTestApp.StartAsync(_database, new() { ["CleanUp:Enabled"] = "false" });
        var job = app.Services.GetRequiredService<CleanUpJob>();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            await using var scope = app.Services.CreateAsyncScope();
            await job.Run(new CleanUpSettings(), scope.ServiceProvider, CancellationToken.None);
        })));
        Assert.That(await SessionTests.RowsLeftAsync(_database), Is.EqualTo("alive alive alive"));
    }

    [Test]
    public async Task Random_data_makes_accounts_but_no_sessions_and_keys()
    {
        await _database.MigrateAsync();
        await using var db = _database.Open();
        await db.Populate(30, 10, NullLogger.Instance);
        int[] filled = [db.Accounts.Count(), db.AccountLogins.Count(), db.AccountPermissions.Count(), db.Members.Count()];
        int[] leftOut =
        [
            db.AccountSessions.Count(), db.AccountTokens.Count(), db.AccountStates.Count(), db.AccountProtectionKeys.Count(), db.AccountAttempts.Count()
        ];
        Assert.That(filled, Is.All.EqualTo(30));
        Assert.That(leftOut, Is.All.Zero);
    }

    [Test]
    public async Task A_copy_takes_all_tables_along([Values] bool fromSqlite)
    {
        await using var sqlite = new AccountsDatabase();
        await sqlite.MigrateAsync();
        await _database.MigrateAsync();
        var (from, to) = fromSqlite ? (sqlite, _database) : (_database, sqlite);
        await from.AddAsync(oneRowOfEach());
        using var log = new TestLog();
        await using var services = new ServiceCollection().AddLogging(b => b.AddProvider(log)).BuildServiceProvider();
        var command = CliHelper.Parse(["database", "copy", "--to-db-connection-string", "target", "--accept-data-loss"],
            o => o.AddDatabaseCliOptions<DatabaseEngine>((info, _) => (info.ConnectionString == null ? from : to).Open()));
        Assert.That(await command.CliAction!(services), Is.Zero, log.Text);
        var expected = await contentOf(from);
        Assert.That(expected, Has.Length.EqualTo(10), "one row in each table, and a second account");
        Assert.That(await contentOf(to), Is.EqualTo(expected));
    }

    // The other server does all of its start between the moment when this one looks for the row and the moment when it adds it.
    private async Task anotherServerIsFasterWith<TEntity>()
    {
        var other = new Before<TEntity>(async () => await (await AccountsTestApp.StartAsync(_database)).DisposeAsync());
        await using var app = await AccountsTestApp.StartAsync(_database, builder: b => b.Services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(other)));
        Assert.That(other.HasRun, Is.True);
        await assertOneOfEach();
        await using var third = await AccountsTestApp.StartAsync(_database);
        var cookie = await app.SignInAsync((await _database.AddAccountAsync()).Id);
        Assert.That(await third.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK), "this server uses the key that was stored");
    }

    private async Task assertOneOfEach()
    {
        await using var db = _database.Open();
        Assert.That(await db.AccountStates.Select(s => s.Name).ToArrayAsync(), Is.EqualTo([AccountState.Administrators]));
        Assert.That(await db.AccountProtectionKeys.Select(k => k.Id).ToArrayAsync(), Is.EqualTo(["first"]));
    }

    private async Task assertTaken(object row, string? because = null) =>
        Assert.That((await Assert.CatchAsync<DbUpdateException>(() => _database.AddAsync(row), because ?? ""))!.IsUniqueViolation(), Is.True, because ?? "");

    private static AccountLogin login(Account owner, string provider, string subject) => new()
    {
        AccountId = owner.Id,
        Provider = provider,
        Issuer = "https://issuer.example.com",
        Subject = subject,
        IdentityKey = AccountLogin.IdentityKeyOf(provider, "https://issuer.example.com", subject)
    };

    private static object[] oneRowOfEach()
    {
        var owner = AccountsDatabase.NewAccount("ada");
        owner.LastDirectoryCheck = noon;
        return
        [
            // Two without a confirmed address: a unique index of SQL Server would take the second null for a duplicate, without a filter.
            owner, AccountsDatabase.NewAccount("ben"), login(owner, "google", "abc"),
            new AccountPermission { AccountId = owner.Id, Permission = "SuperAdmin", Source = AccountPermissionSource.Directory },
            new AccountSession { AccountId = owner.Id, SecretHash = "secret", Created = noon, LastSeen = noon, Ends = noon.AddDays(1) },
            new AccountToken { AccountId = owner.Id, Hash = "token", Purpose = AccountTokenPurpose.ResetPassword, Ends = noon },
            new AccountState { Name = AccountState.SetupDone, Changed = noon },
            new AccountProtectionKey { Id = "first", Xml = $"<key>{new string('x', 5000)}</key>" },
            new AccountAttempt { Kind = AccountAttemptKind.DirectoryLogin, NameKey = "name", ClientHash = "client", At = noon },
            new Member { AccountId = owner.Id, City = "P\u00e9cs" }
        ];
    }

    private static async Task<string[]> contentOf(AccountsDatabase database)
    {
        await using var db = database.Open();
        object[] rows =
        [
            .. await db.Accounts.OrderBy(a => a.UserName).ToArrayAsync(), .. await db.AccountLogins.ToArrayAsync(), .. await db.AccountPermissions.ToArrayAsync(),
            .. await db.AccountSessions.ToArrayAsync(), .. await db.AccountTokens.ToArrayAsync(), .. await db.AccountStates.ToArrayAsync(),
            .. await db.AccountProtectionKeys.ToArrayAsync(), .. await db.AccountAttempts.ToArrayAsync(), .. await db.Members.ToArrayAsync()
        ];
        return [.. rows.Select(r => JsonSerializer.Serialize(r, r.GetType()))];
    }
}
