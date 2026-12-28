using System.Net;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Sessions;

/// <summary>
/// A server that ends sessions does not remember what other requests have read at the same moment, on each engine. SQLite needs no server;
/// the others run with the live tests.
/// </summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class RememberedSessionTests(DatabaseEngine engine)
{
    private const string Password = "correct horse";

    private AccountsDatabase _database = null!;
    private BeforeTransaction _transaction = null!;
    private BeforeCommand _command = null!;
    private WebApplication _app = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        (_database, _transaction, _command) = (new AccountsDatabase(engine, inFile: true), new BeforeTransaction(), new BeforeCommand());
        _app = await AccountsTestApp.StartAsync(_database, new() { ["SessionCheckInterval"] = "01:00:00" }, builder: b =>
            b.Services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(_transaction, _command)));
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Test]
    public async Task What_a_request_has_read_before_the_end_is_not_remembered()
    {
        var ada = await _database.AddAccountAsync();
        var (here, there) = (await _app.SignInAsync(ada.Id), await _app.SignInAsync(ada.Id));
        // The session is read already, the permissions are not.
        _command.Do(async () => (await _app.SendAsync(HttpMethod.Delete, "api/account/sessions", here)).EnsureSuccessStatusCode(),
            "SELECT", "AccountPermissions");
        Assert.That(await _app.StatusOfAsync("test/member", there), Is.EqualTo(HttpStatusCode.OK), "It came first.");
        Assert.That(await _app.StatusOfAsync("test/member", there), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase("password", Description = "ends all sessions")]
    [TestCase("login", Description = "ends the old session of the browser")]
    public async Task What_a_request_reads_before_the_commit_is_not_remembered(string what)
    {
        var ada = AccountsDatabase.NewAccount("ada");
        ada.PasswordHash = Passwords.Hash(Password);
        await _database.AddAsync(ada);
        var ended = await _app.SignInAsync(ada.Id);
        Task<HttpStatusCode>? between = null;
        _transaction.AtCommit = async () =>
        {
            between = Task.Run(() => _app.StatusOfAsync("test/member", ended));
            // SQL Server makes it wait for the commit. The others let it in, because for them the session has not ended yet.
            if (engine == DatabaseEngine.SqlServer)
                await Task.Delay(TimeSpan.FromSeconds(1));
            else
                Assert.That(await between, Is.EqualTo(HttpStatusCode.OK));
        };
        using var answer = what == "login"
            ? await _app.PostAsync("api/account/login", new { userName = "ada", password = Password }, ended)
            : await _app.SendJsonAsync(HttpMethod.Put, "api/account/password", new { password = Password, newPassword = "battery staple" }, ended);
        Assert.That(answer.IsSuccessStatusCode, Is.True);
        await between!;
        Assert.That(await _app.StatusOfAsync("test/member", ended), Is.EqualTo(HttpStatusCode.Unauthorized));
    }
}
