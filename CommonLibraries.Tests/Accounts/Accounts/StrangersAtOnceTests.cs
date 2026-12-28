using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Sessions;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Accounts;

/// <summary>
/// People who have nothing to do with each other change their accounts at the same moment. Each change ends sessions or links of its own
/// account, and may not run into an error because of the others. SQLite needs no server; the others run with the live tests.
/// </summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class StrangersAtOnceTests(DatabaseEngine engine)
{
    private const int People = 4;
    private const string Password = "correct horse";

    private static readonly string hash = Passwords.Hash(Password);

    // SQLite lets one write after the other, so there is little to find.
    private readonly int _rounds = engine == DatabaseEngine.Sqlite ? 2 : 20;

    private AccountsDatabase _database = null!;
    private WebApplication _app = null!;
    private Guid _administrator;

    public enum Change
    {
        ResetPassword,
        ChangePassword,
        ChangeEmail,
        ConfirmEmail,
        SignOutEverywhere,
        Disable
    }

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        _database = new AccountsDatabase(engine);
        _app = await AccountsTestApp.StartAsync(_database);
        _administrator = (await _database.AddAccountAsync("root", "SuperAdmin")).Id;
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Test]
    public async Task The_same_change_of_many_people_at_once_works([Values] Change change, [Values] bool isFilled)
    {
        if (isFilled)
            await fillAsync();
        await changeAtOnceAsync(Enumerable.Repeat(change, People));
    }

    [Test]
    public async Task Different_changes_of_many_people_at_once_work([Values] bool isFilled)
    {
        if (isFilled)
            await fillAsync();
        await changeAtOnceAsync([.. Enum.GetValues<Change>(), .. Enum.GetValues<Change>()]);
    }

    private async Task changeAtOnceAsync(IEnumerable<Change> changes)
    {
        var errors = new List<string>();
        for (var round = 0; round < _rounds; round++)
        {
            var work = new List<Func<Task>>();
            foreach (var change in changes)
                work.Add(await prepareAsync(change, $"user{round}x{work.Count}"));
            var results = await Task.WhenAll(work.Select(one => Task.Run(() => errorOfAsync(one))));
            errors.AddRange(results.OfType<string>());
        }
        Assert.That(errors, Is.Empty, $"{errors.Count} of {_rounds * changes.Count()} changes failed");
    }

    private static async Task<string?> errorOfAsync(Func<Task> change)
    {
        try
        {
            await change();
            return null;
        }
        catch (Exception ex)
        {
            return ex.ToString();
        }
    }

    /// <summary>Makes an account with links and sessions, and returns what changes it.</summary>
    private async Task<Func<Task>> prepareAsync(Change change, string name)
    {
        var account = AccountsDatabase.NewAccount(name, ComparisonForm.Of($"{name}@example.com"));
        account.Email = $"{name}@example.com";
        account.PasswordHash = hash;
        await _database.AddAsync(account, sessionOf(account), sessionOf(account));
        var confirm = await linkAsync(account, AccountTokenPurpose.ConfirmEmail);
        var reset = await linkAsync(account, AccountTokenPurpose.ResetPassword);
        if (change == Change.ConfirmEmail)
            await addClaimAsync(account);
        return change switch
        {
            Change.ResetPassword => () => withAsync<ILocalPasswordService>(s => s.ResetAsync(reset, "battery staple", null, default)),
            Change.ConfirmEmail => () => withAsync<IAccountEmailService>(s => s.ConfirmAsync(confirm, default)),
            Change.ChangePassword => () => changePasswordAsync(account.Id),
            Change.ChangeEmail => () => withAsync<IAccountEmailService>(s => s.ChangeOwnAsync(account.Id, hash, $"new-{name}@example.com", default)),
            Change.SignOutEverywhere => () => withAsync<ISessionService>(s => s.EndAllAsync(account.Id)),
            _ => () => withAsync<IAccountAdministrationService>(s => s.SetDisabledAsync(_administrator, account.Id, true, default))
        };
    }

    /// <summary>Somebody else has registered with the address too, and loses it with the links that were sent to it.</summary>
    private async Task addClaimAsync(Account account)
    {
        var other = AccountsDatabase.NewAccount($"{account.UserName}-too", account.EmailKey);
        other.Email = account.Email;
        await _database.AddAsync(other);
        await linkAsync(other, AccountTokenPurpose.ConfirmEmail);
    }

    private async Task<string> linkAsync(Account account, AccountTokenPurpose purpose)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAccountTokenService>().CreateAsync(account.Id, purpose, account.EmailKey, default);
    }

    private async Task changePasswordAsync(Guid accountId)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        await scope.ServiceProvider.GetRequiredService<ILocalPasswordService>().ChangeAsync(context, accountId, hash, "battery staple", default);
    }

    /// <summary>Links and sessions of many others. With few rows, some databases read the whole table, although there is an index.</summary>
    private async Task fillAsync()
    {
        var rows = new List<object>();
        for (var i = 0; i < 1000; i++)
        {
            var account = AccountsDatabase.NewAccount($"other{i}");
            rows.Add(account);
            rows.Add(sessionOf(account));
            rows.Add(new AccountToken { Hash = randomHash(), AccountId = account.Id, Purpose = AccountTokenPurpose.ConfirmEmail, Ends = DateTime.UtcNow.AddDays(1) });
        }
        await _database.AddAsync([.. rows]);
    }

    private static AccountSession sessionOf(Account account) => new()
    {
        Id = Guid.NewGuid(),
        AccountId = account.Id,
        SecretHash = randomHash(),
        Created = DateTime.UtcNow,
        LastSeen = DateTime.UtcNow,
        Ends = DateTime.UtcNow.AddDays(1),
        Slides = true
    };

    private static string randomHash() => $"{Guid.NewGuid():N}{Guid.NewGuid():N}";

    private async Task withAsync<TService>(Func<TService, Task> work) where TService : notnull
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
