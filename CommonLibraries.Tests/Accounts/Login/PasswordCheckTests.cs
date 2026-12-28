using System.Net;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Login;

/// <summary>
/// What happens while a password is checked, which takes long, on each engine. The person of these tests sets a new password with a link
/// on another server, because a stranger knows the old one. SQLite needs no server; the others run with the live tests.
/// </summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class PasswordCheckTests(DatabaseEngine engine)
{
    private const string Known = "correct horse";
    private const string Fresh = "battery staple";
    private const string Strangers = "a third password";

    private AccountsDatabase _database = null!;
    private BeforeTransaction _transaction = null!;
    private BeforeCommand _command = null!;
    private WebApplication _app = null!;
    private WebApplication _other = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        (_database, _transaction, _command) = (new AccountsDatabase(engine), new BeforeTransaction(), new BeforeCommand());
        _app = await AccountsTestApp.StartAsync(_database, sender: "203.0.113.7", builder: b =>
            b.Services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(_transaction, _command)));
        _other = await AccountsTestApp.StartAsync(_database);
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _other.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Test]
    public async Task A_sign_in_with_a_password_that_was_replaced_meanwhile_leaves_no_session()
    {
        var ada = await addAdaAsync();
        _transaction.Action = async () => Assert.That(await resetAsync(ada), Is.EqualTo(HttpStatusCode.NoContent));
        using var late = await signInAsync(_app, Known);
        Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await AccountsTestApp.ErrorOfAsync(late), Does.Contain("The user name or the password is not right"));
        Assert.That(late.Headers.Contains("Set-Cookie"), Is.False);
        Assert.That(await openSessionsAsync(), Is.Zero);
    }

    [Test]
    public async Task A_sign_in_to_an_account_that_was_disabled_meanwhile_leaves_no_session()
    {
        await addAdaAsync();
        _transaction.Action = async () =>
        {
            await using var db = _database.Open();
            await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, true));
        };
        using var late = await signInAsync(_app, Known);
        Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        // It would come back to life when the account is enabled again.
        Assert.That(await openSessionsAsync(), Is.Zero);
    }

    [Test]
    public async Task A_new_password_ends_a_session_that_is_beginning([Values] bool withNewPassword)
    {
        var ada = await addAdaAsync();
        var cookie = await _app.SignInAsync(ada.Id);
        Task<HttpStatusCode>? reset = null;
        _transaction.AtCommit = async () =>
        {
            reset = Task.Run(() => resetAsync(ada));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(reset.IsCompleted, Is.False, "It has to wait, or it would not see the new session.");
        };
        using var signedIn = withNewPassword
            ? await _app.SendJsonAsync(HttpMethod.Put, "api/account/password", new { password = Known, newPassword = Strangers }, cookie)
            : await signInAsync(_app, Known);
        Assert.That(signedIn.IsSuccessStatusCode, Is.True);
        Assert.That(await reset!, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await openSessionsAsync(), Is.Zero);
        Assert.That(await _app.StatusOfAsync("test/member", AccountsTestApp.CookieOf(signedIn)), Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase("password")]
    [TestCase("email")]
    public async Task A_change_with_a_password_that_was_replaced_meanwhile_is_refused(string what)
    {
        var ada = await addAdaAsync();
        var cookie = await _app.SignInAsync(ada.Id);
        _transaction.Action = async () => Assert.That(await resetAsync(ada), Is.EqualTo(HttpStatusCode.NoContent));
        using var late = await _app.SendJsonAsync(HttpMethod.Put, $"api/account/{what}", what == "email"
            ? new { password = Known, email = "stranger@example.com" }
            : new { password = Known, newPassword = Strangers }, cookie);
        Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await AccountsTestApp.ErrorOfAsync(late), Does.Contain("The user name or the password is not right"));
        await using var db = _database.Open();
        var now = await db.Accounts.AsNoTracking().SingleAsync();
        Assert.That(now.Email, Is.EqualTo("ada@example.com"));
        Assert.That(Passwords.IsRight(now.PasswordHash, Fresh, out _), Is.True);
        Assert.That(await openSessionsAsync(), Is.Zero);
    }

    [Test]
    public async Task A_reset_and_a_change_of_the_address_do_not_block_each_other()
    {
        var ada = await addAdaAsync();
        var cookie = await _app.SignInAsync(ada.Id);
        Task<HttpResponseMessage>? change = null;
        _command.Do(async () =>
        {
            change = Task.Run(() => _other.SendJsonAsync(HttpMethod.Put, "api/account/email",
                new { password = Known, email = "stranger@example.com" }, cookie));
            await Task.Delay(TimeSpan.FromSeconds(2));
        }, "UPDATE", "PasswordHash");
        Assert.That(await resetAsync(ada, _app), Is.EqualTo(HttpStatusCode.NoContent));
        using var refused = await change!;
        // Some engines let it read its session before the reset is done, others make it wait.
        Assert.That(refused.StatusCode, Is.AnyOf(HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized));
        await using var db = _database.Open();
        Assert.That(await db.Accounts.Select(a => a.Email).SingleAsync(), Is.EqualTo("ada@example.com"));
    }

    [Test]
    public async Task Of_two_sign_ins_that_replace_an_old_hash_at_once_both_work()
    {
        await addAdaAsync(oldHash());
        _command.Do(async () => (await signInAsync(_other, Known)).EnsureSuccessStatusCode(), "UPDATE", "PasswordHash");
        using var second = await signInAsync(_app, Known);
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await openSessionsAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task An_old_hash_does_not_come_back_after_a_new_password()
    {
        var ada = await addAdaAsync(oldHash());
        _command.Do(async () => Assert.That(await resetAsync(ada), Is.EqualTo(HttpStatusCode.NoContent)), "UPDATE", "PasswordHash");
        using var late = await signInAsync(_app, Known);
        Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await signInAsync(_app, Fresh)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_name_without_an_account_takes_as_many_queries_as_one_with()
    {
        await addAdaAsync();
        var queries = new Dictionary<string, List<int>> { ["ada"] = [], ["nobody"] = [] };
        // One less than the limit. After that one, the listeners hear of an account.
        for (var i = 0; i < 4; i++)
            foreach (var (name, counts) in queries)
            {
                var before = _command.Count;
                Assert.That((await signInAsync(_app, "a wrong one", name)).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                counts.Add(_command.Count - before);
            }
        Assert.That(queries["nobody"], Is.EqualTo(queries["ada"]));
    }

    private async Task<Account> addAdaAsync(string? hash = null)
    {
        var ada = AccountsDatabase.NewAccount("ada", ComparisonForm.Of("ada@example.com"));
        (ada.Email, ada.PasswordHash) = ("ada@example.com", hash ?? Passwords.Hash(Known));
        await _database.AddAsync(ada);
        return ada;
    }

    /// <summary>Sets another password with a link, on the other server unless a test says otherwise.</summary>
    private async Task<HttpStatusCode> resetAsync(Account account, WebApplication? app = null)
    {
        string token;
        await using (var scope = _other.Services.CreateAsyncScope())
            token = await scope.ServiceProvider.GetRequiredService<IAccountTokenService>()
                .CreateAsync(account.Id, AccountTokenPurpose.ResetPassword, null, default);
        using var answer = await (app ?? _other).PostAsync("api/account/password/reset", new { token, newPassword = Fresh });
        return answer.StatusCode;
    }

    private async Task<int> openSessionsAsync()
    {
        await using var db = _database.Open();
        return await db.AccountSessions.CountAsync(s => s.Revoked == null);
    }

    private static string oldHash() =>
        new PasswordHasher<object>(Options.Create(new PasswordHasherOptions { IterationCount = 1000 })).HashPassword(new object(), Known);

    private static Task<HttpResponseMessage> signInAsync(WebApplication app, string password, string userName = "ada") =>
        app.PostAsync("api/account/login", new { userName, password });
}
