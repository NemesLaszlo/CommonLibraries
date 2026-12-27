using System.Text.Json;
using CommonLibraries.Accounts.Database;
using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.Tests.Infrastructure;
using CommonLibraries.Tests.Live;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CommonLibraries.Tests.Accounts;

/// <summary>The tables on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class AccountTablesTests(DatabaseEngine engine)
{
    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private AccountsDatabase _database = null!;

    [OneTimeSetUp]
    public void NeedServer()
    {
        if (engine != DatabaseEngine.Sqlite)
            LiveTests.NeedServers();
    }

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
            await app.Services.InitializeAccountsAsync();
        })));
        await using var migrated = _database.Open();
        Assert.That((await migrated.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(1));
        Assert.That(await migrated.AccountStates.Select(s => s.Key).ToArrayAsync(), Is.EqualTo([AccountState.Administrators]));
    }

    [TestCase("jose", "jos\u00e9", false)]
    [TestCase("strasse", "stra\u00dfe", false)]
    [TestCase("anna", "anna ", true)]
    [TestCase("Anna", "aNNA", true)]
    [TestCase("jos\u00e9", "JOSE\u0301", true)]
    public async Task Names_are_the_same_on_every_engine(string first, string second, bool same)
    {
        await _database.MigrateAsync();
        await add(account(first));
        if (same)
            await assertTaken(account(second));
        else
            await add(account(second));
        await using var db = _database.Open();
        var key = ComparisonForm.Of(second);
        Assert.That((await db.Accounts.SingleAsync(a => a.UserNameKey == key)).UserName, Is.EqualTo(same ? first : second));
    }

    [Test]
    public async Task Only_a_confirmed_address_is_reserved()
    {
        await _database.MigrateAsync();
        var key = ComparisonForm.Of("ada@example.com");
        await add(account("one", key), account("two", key), account("three", key, key));
        await assertTaken(account("four", key, key));
    }

    [Test]
    public async Task External_ids_that_differ_in_case_are_two_users()
    {
        await _database.MigrateAsync();
        var owner = account("ada");
        await add(owner, login(owner, "abc"), login(owner, "ABC"));
        await assertTaken(login(owner, "abc"));
    }

    [Test]
    public async Task Other_errors_are_not_taken_for_a_row_that_exists()
    {
        await _database.MigrateAsync();
        await add(new AccountState { Key = "one", Changed = noon });
        await assertTaken(new AccountState { Key = "one", Changed = noon });
        var missingAccount = await Assert.CatchAsync<DbUpdateException>(() => add(new Member { AccountId = Guid.NewGuid() }));
        Assert.That(missingAccount!.IsUniqueViolation(), Is.False);
    }

    [Test]
    public async Task Times_are_read_as_UTC()
    {
        await _database.MigrateAsync();
        var saved = account("ada");
        saved.LastDirectoryCheck = noon;
        await add(saved, new AccountState { Key = "one", Changed = noon });
        await using var db = _database.Open();
        var times = new[] { (await db.Accounts.SingleAsync()).LastDirectoryCheck!.Value, (await db.AccountStates.SingleAsync()).Changed };
        Assert.That(times.Select(t => (t, t.Kind)), Is.All.EqualTo((noon, DateTimeKind.Utc)));
        Assert.That(await db.AccountStates.CountAsync(s => s.Changed <= noon), Is.EqualTo(1));
    }

    [Test]
    public async Task Everything_of_an_account_goes_away_with_it()
    {
        await _database.MigrateAsync();
        await add(oneRowOfEach());
        await using var db = _database.Open();
        await db.Accounts.ExecuteDeleteAsync();
        int[] left =
        [
            await db.AccountLogins.CountAsync(), await db.AccountRoles.CountAsync(), await db.AccountSessions.CountAsync(),
            await db.AccountTokens.CountAsync(), await db.Members.CountAsync()
        ];
        Assert.That(left, Is.All.Zero);
        Assert.That(await db.AccountKeys.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Random_data_makes_accounts_but_no_sessions_and_keys()
    {
        await _database.MigrateAsync();
        await using var db = _database.Open();
        await db.Populate(30, 10, NullLogger.Instance);
        int[] filled = [db.Accounts.Count(), db.AccountLogins.Count(), db.AccountRoles.Count(), db.Members.Count()];
        int[] leftOut = [db.AccountSessions.Count(), db.AccountTokens.Count(), db.AccountStates.Count(), db.AccountKeys.Count(), db.AccountAttempts.Count()];
        Assert.That(filled, Is.All.EqualTo(30));
        Assert.That(leftOut, Is.All.Zero);
    }

    [Test]
    public async Task A_copy_takes_all_tables_along([Values] bool fromSqlite)
    {
        await using var sqlite = await new AccountsDatabase().MigrateAsync();
        await _database.MigrateAsync();
        var (from, to) = fromSqlite ? (sqlite, _database) : (_database, sqlite);
        await using (var source = from.Open())
        {
            source.AddRange(oneRowOfEach());
            await source.SaveChangesAsync();
        }
        using var log = new TestLog();
        await using var services = new ServiceCollection().AddLogging(b => b.AddProvider(log)).BuildServiceProvider();
        var command = CliHelper.Parse(["database", "copy", "--to-db-connection-string", "target", "--accept-data-loss"],
            o => o.AddDatabaseCliOptions<DatabaseEngine>((info, _) => (info.ConnectionString == null ? from : to).Open()));
        Assert.That(await command.CliAction!(services), Is.Zero, log.Text);
        var expected = await contentOf(from);
        Assert.That(expected, Has.Length.EqualTo(10), "one row in each table, and a second account");
        Assert.That(await contentOf(to), Is.EqualTo(expected));
    }

    private async Task assertTaken(object row) =>
        Assert.That((await Assert.CatchAsync<DbUpdateException>(() => add(row)))!.IsUniqueViolation(), Is.True);

    private async Task add(params object[] rows)
    {
        await using var db = _database.Open();
        db.AddRange(rows);
        await db.SaveChangesAsync();
    }

    private static Account account(string name, string? emailKey = null, string? reservedEmailKey = null) => new()
    {
        Id = Guid.NewGuid(),
        UserName = name,
        UserNameKey = ComparisonForm.Of(name),
        DisplayName = name,
        EmailKey = emailKey,
        ReservedEmailKey = reservedEmailKey
    };

    private static AccountLogin login(Account owner, string subject) => new()
    {
        AccountId = owner.Id,
        Provider = "google",
        Issuer = "https://accounts.google.com",
        Subject = subject,
        IdentityKey = AccountLogin.IdentityKeyOf("google", "https://accounts.google.com", subject)
    };

    private static object[] oneRowOfEach()
    {
        var owner = account("ada");
        owner.LastDirectoryCheck = noon;
        return
        [
            // Two without a confirmed address: a unique index of SQL Server would take the second null for a duplicate, without a filter.
            owner, account("ben"), login(owner, "abc"),
            new AccountRole { AccountId = owner.Id, Role = "Admin", Source = AccountRoleSource.Directory },
            new AccountSession { AccountId = owner.Id, SecretHash = "secret", Created = noon, LastSeen = noon, Ends = noon.AddDays(1) },
            new AccountToken { AccountId = owner.Id, Hash = "token", Purpose = AccountTokenPurpose.ResetPassword, Ends = noon },
            new AccountState { Key = AccountState.SetupDone, Changed = noon },
            new AccountKey { Id = "first", Xml = $"<key>{new string('x', 5000)}</key>" },
            new AccountAttempt { Kind = AccountAttemptKind.DirectoryLogin, NameKey = "name", ClientHash = "client", At = noon },
            new Member { AccountId = owner.Id, City = "P\u00e9cs" }
        ];
    }

    private static async Task<string[]> contentOf(AccountsDatabase database)
    {
        await using var db = database.Open();
        object[] rows =
        [
            .. await db.Accounts.OrderBy(a => a.UserName).ToArrayAsync(), .. await db.AccountLogins.ToArrayAsync(), .. await db.AccountRoles.ToArrayAsync(),
            .. await db.AccountSessions.ToArrayAsync(), .. await db.AccountTokens.ToArrayAsync(), .. await db.AccountStates.ToArrayAsync(),
            .. await db.AccountKeys.ToArrayAsync(), .. await db.AccountAttempts.ToArrayAsync(), .. await db.Members.ToArrayAsync()
        ];
        return [.. rows.Select(r => JsonSerializer.Serialize(r, r.GetType()))];
    }
}
