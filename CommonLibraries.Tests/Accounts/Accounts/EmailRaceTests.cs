using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Tests.Accounts.Login.Directory;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Accounts;

/// <summary>
/// Two people prove one email address at the same moment, on two servers, in every way that there is. One of them gets it, and neither runs
/// into an error of the database. SQLite needs no server; the others run with the live tests.
/// </summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class EmailRaceTests(DatabaseEngine engine)
{
    public enum Way
    {
        Link,
        Reset,
        Directory,
        Provider
    }

    // Two requests rarely meet at the worst moment, so one round would prove little. SQLite lets one write after the other anyway.
    private readonly int _rounds = engine == DatabaseEngine.Sqlite ? 3 : 50;

    private DirectoryTestApp _test = null!;
    private WebApplication _first = null!;
    private WebApplication _second = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        _test = new DirectoryTestApp(engine);
        _first = await _test.StartAsync();
        _second = await _test.StartAsync();
    }

    [TearDown]
    public async Task Stop()
    {
        await _first.DisposeAsync();
        await _second.DisposeAsync();
        await _test.DisposeAsync();
    }

    [TestCase(Way.Link, Way.Link)]
    [TestCase(Way.Link, Way.Reset)]
    [TestCase(Way.Link, Way.Directory)]
    [TestCase(Way.Link, Way.Provider)]
    [TestCase(Way.Reset, Way.Reset)]
    [TestCase(Way.Reset, Way.Directory)]
    [TestCase(Way.Reset, Way.Provider)]
    [TestCase(Way.Directory, Way.Directory)]
    [TestCase(Way.Directory, Way.Provider)]
    [TestCase(Way.Provider, Way.Provider)]
    public async Task Of_two_who_prove_one_address_at_once_one_gets_it(Way one, Way other)
    {
        for (var round = 0; round < _rounds; round++)
        {
            var address = $"round{round}@example.com";
            // Somebody else has registered with it too, and both take it away there.
            await addLocalAsync($"eve{round}", address);
            var ada = await prepareAsync(_first, one, $"ada{round}", address);
            var ben = await prepareAsync(_second, other, $"ben{round}", address);
            await Task.WhenAll(Task.Run(() => unlessRefusedAsync(ada)), Task.Run(() => unlessRefusedAsync(ben)));

            await using var db = _test.Database.Open();
            var key = ComparisonForm.Of(address);
            var holders = await db.Accounts.Where(a => a.EmailKey == key || a.ReservedEmailKey == key).ToListAsync();
            Assert.That(holders, Has.Count.EqualTo(1), $"round {round}");
            Assert.That(holders[0].ReservedEmailKey, Is.EqualTo(key), $"round {round}");
            Assert.That(holders[0].UserName, Does.Not.StartWith("eve"));
        }
    }

    /// <summary>Whoever comes second may hear that the address is taken, or that the link does not work any more. Nothing else.</summary>
    private static async Task unlessRefusedAsync(Func<Task> prove)
    {
        try
        {
            await prove();
        }
        catch (AppException)
        {
            // Which of the two it is depends on the moment. The database shows who has the address.
        }
    }

    /// <summary>Does everything that comes before the person proves the address, and returns what proves it.</summary>
    private async Task<Func<Task>> prepareAsync(WebApplication app, Way way, string name, string address)
    {
        switch (way)
        {
            case Way.Link:
                var link = await linkAsync(await addLocalAsync(name, address), AccountTokenPurpose.ConfirmEmail);
                return () => withAsync<IAccountEmailService>(app, s => s.ConfirmAsync(link, default));
            case Way.Reset:
                var reset = await linkAsync(await addLocalAsync(name, address), AccountTokenPurpose.ResetPassword);
                return () => withAsync<ILocalPasswordService>(app, s => s.ResetAsync(reset, "battery staple", null, default));
            case Way.Directory:
                var account = AccountsDatabase.NewAccount(name);
                account.Source = AccountSource.Directory;
                await _test.Database.AddAsync(account);
                var person = new DirectoryUser(name, name, null, address, []);
                return () => withAsync<IDirectoryUpdateService>(app, s => s.UpdateAsync(account.Id, person, default));
            default:
                var identity = new ExternalIdentity("google", "issuer", name);
                var user = new NewAccount(name) { Source = AccountSource.OAuth, Email = address };
                return () => withAsync<IExternalAccountService>(app,
                    s => s.CreateAsync(identity, user, FirstAdministrator.Never, isEmailConfirmed: true, default));
        }
    }

    private async Task<Account> addLocalAsync(string name, string address)
    {
        var account = AccountsDatabase.NewAccount(name, ComparisonForm.Of(address));
        account.Email = address;
        await _test.Database.AddAsync(account);
        return account;
    }

    private async Task<string> linkAsync(Account account, AccountTokenPurpose purpose)
    {
        var token = "";
        await withAsync<IAccountTokenService>(_first, async s => token = await s.CreateAsync(account.Id, purpose, account.EmailKey, default));
        return token;
    }

    private static async Task withAsync<TService>(WebApplication app, Func<TService, Task> work) where TService : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
