using System.Net;
using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework.Interfaces;
using static CommonLibraries.Tests.Accounts.Login.Directory.DirectoryTestApp;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>
/// The email addresses of people of a directory on each engine: they count as confirmed. SQLite needs no server; the others run with the live
/// tests.
/// </summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class DirectoryAddressTests(DatabaseEngine engine)
{
    private const string Address = "ada@example.com";
    private const string Warning = "has no email address and gets no emails";

    private DirectoryTestApp _test = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => _test = new DirectoryTestApp(engine);

    [TearDown]
    public async Task Stop()
    {
        // An answer with 500 does not say why. The log does.
        if (TestContext.CurrentContext.Result.Outcome.Status == TestStatus.Failed)
            await TestContext.Out.WriteLineAsync(_test.Log.Text);
        await _test.DisposeAsync();
    }

    [Test]
    public async Task Whoever_is_signed_in_gets_the_new_address_of_the_directory()
    {
        _test.Directory.Set("1", "ada", Address);
        await using var app = await _test.StartAsync();
        var (cookie, _) = await EnterAsync(app, "ada");
        Assert.That(await addressOfAsync("ada"), Is.EqualTo((Address, true)));

        _test.Directory.Set("1", "ada", "King@example.com");
        await recheckAsync(app, cookie, 1);
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(("King@example.com", true)));
        _test.Directory.Set("1", "ada", "king@example.com");
        await recheckAsync(app, cookie, 2);
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(("king@example.com", true)), "as the directory writes it");

        // Nobody can use this one, so it says nothing about the address from before.
        _test.Directory.Set("1", "ada", "not an address");
        await recheckAsync(app, cookie, 3);
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(("king@example.com", true)));
    }

    [TestCase("")]
    [TestCase(null)]
    public async Task Without_an_address_in_the_directory_there_is_none_here(string? none)
    {
        _test.Directory.Set("1", "ada", Address);
        await using var app = await _test.StartAsync();
        var (cookie, _) = await EnterAsync(app, "ada");
        _test.Directory.Set("1", "ada", none);
        await recheckAsync(app, cookie, 1);
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(((string?)null, false)));

        // The company has given it to somebody else.
        _test.Directory.Set("2", "ben", Address);
        await EnterAsync(app, "ben");
        Assert.That(await addressOfAsync("ben"), Is.EqualTo((Address, true)));
    }

    [Test]
    public async Task Whoever_has_left_gives_the_address_up_and_whoever_is_disabled_keeps_it([Values] bool isDisabled)
    {
        _test.Directory.Set("1", "ada", Address);
        await using var app = await _test.StartAsync();
        var (cookie, _) = await EnterAsync(app, "ada");
        if (isDisabled)
            _test.Directory.Disabled["1"] = true;
        else
            _test.Directory.Remove("1");
        await recheckAsync(app, cookie, 1, HttpStatusCode.Unauthorized);
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(isDisabled ? (Address, true) : ((string?)null, false)));
    }

    [Test]
    public async Task Whoever_only_claimed_the_address_loses_it()
    {
        await using var app = await _test.StartAsync();
        // A stranger has registered with the address of a colleague. The link to confirm it went to the colleague.
        await addLocalAsync("eve", isConfirmed: false);
        var token = await linkForAsync("eve");
        _test.Directory.Set("1", "ada", "ADA@example.com");
        await EnterAsync(app, "ada");
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(("ADA@example.com", true)));
        Assert.That(await addressOfAsync("eve"), Is.EqualTo(((string?)null, false)));
        Assert.That(await confirmAsync(app, token), Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(_test.Log.Text, Does.Not.Contain(Warning));
    }

    [Test]
    public async Task An_address_that_another_account_has_confirmed_comes_when_that_one_gives_it_up()
    {
        await using var app = await _test.StartAsync();
        await addLocalAsync("eve", isConfirmed: true);
        _test.Directory.Set("1", "ada", Address);
        var (cookie, user) = await EnterAsync(app, "ada");
        Assert.That(user["email"], Is.Null);
        await EnterAsync(app, "ada");
        await recheckAsync(app, cookie, 1);
        await recheckAsync(app, cookie, 2);
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(((string?)null, false)));
        Assert.That(await addressOfAsync("eve"), Is.EqualTo((Address, true)));
        Assert.That(_test.Log.Text.Split(Warning), Has.Length.EqualTo(2), "one line, and not one for each check");
        Assert.That(_test.Log.Text, Does.Not.Contain(Address));
        await using (var db = _test.Database.Open())
            Assert.That(await db.AccountLogins.CountAsync(), Is.EqualTo(1), "nothing is linked");

        await using (var db = _test.Database.Open())
            await db.Accounts.Where(a => a.UserName == "eve").ExecuteDeleteAsync();
        await recheckAsync(app, cookie, 3);
        Assert.That(await addressOfAsync("ada"), Is.EqualTo((Address, true)));
    }

    [Test]
    public async Task A_new_address_that_is_taken_does_not_leave_the_old_one()
    {
        await using var app = await _test.StartAsync();
        await addLocalAsync("eve", isConfirmed: true);
        _test.Directory.Set("1", "ada", "old@example.com");
        await EnterAsync(app, "ada");
        _test.Directory.Set("1", "ada", Address);
        await EnterAsync(app, "ada");
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(((string?)null, false)));
    }

    [Test]
    public async Task Of_two_people_with_one_address_the_first_keeps_it()
    {
        _test.Directory.Set("1", "ada", Address);
        _test.Directory.Set("2", "ben", Address);
        await using var app = await _test.StartAsync();
        var (adas, _) = await EnterAsync(app, "ada");
        var (bens, _) = await EnterAsync(app, "ben");
        for (var round = 1; round < 4; round++)
        {
            await recheckAsync(app, bens, round);
            await recheckAsync(app, adas, round);
            Assert.That(await addressOfAsync("ada"), Is.EqualTo((Address, true)));
            Assert.That(await addressOfAsync("ben"), Is.EqualTo(((string?)null, false)));
        }
        Assert.That(_test.Log.Text.Split(Warning), Has.Length.EqualTo(2));
    }

    [Test]
    public async Task Of_many_people_with_one_address_at_once_one_gets_it()
    {
        await using var first = await _test.StartAsync();
        await using var second = await _test.StartAsync();
        var names = Enumerable.Range(0, 6).Select(i => $"user{i}").ToArray();
        foreach (var name in names)
            _test.Directory.Set(name, name, Address);
        await Task.WhenAll(names.Select((name, i) => EnterAsync(i % 2 == 0 ? first : second, name)));
        await using var db = _test.Database.Open();
        Assert.That(await db.Accounts.CountAsync(a => a.Email != null), Is.EqualTo(1));
        Assert.That(await db.Accounts.CountAsync(a => a.ReservedEmailKey != null), Is.EqualTo(1));
    }

    [Test]
    public async Task When_a_link_and_the_directory_confirm_one_address_at_once_the_first_gets_it([Values] bool directoryFirst, [Values] bool isNew)
    {
        await using var first = await _test.StartAsync(race: true);
        await using var second = await _test.StartAsync();
        if (!isNew)
        {
            _test.Directory.Set("1", "ada");
            await EnterAsync(first, "ada");
        }
        await addLocalAsync("eve", isConfirmed: false);
        var token = await linkForAsync("eve");
        _test.Directory.Set("1", "ada", Address);
        var answer = default(HttpStatusCode);
        Task? late = null;

        // Right before the first one is committed, the second one begins on another server. It has to wait, and not each for the other.
        if (directoryFirst)
        {
            atCommitOf(isNew ? 2 : 1, async () => answer = await confirmAsync(second, token));
            await EnterAsync(first, "ada");
        }
        else
        {
            atCommitOf(1, () => EnterAsync(second, "ada"));
            answer = await confirmAsync(first, token);
        }
        await late!;
        Assert.That(answer, Is.EqualTo(directoryFirst ? HttpStatusCode.BadRequest : HttpStatusCode.NoContent));
        Assert.That(await addressOfAsync(directoryFirst ? "ada" : "eve"), Is.EqualTo((Address, true)));
        Assert.That(await addressOfAsync(directoryFirst ? "eve" : "ada"), Is.EqualTo(((string?)null, false)));

        // The first transaction of a new person makes the account, and the next one stores the address.
        void atCommitOf(int transaction, Func<Task> other) => _test.Race.AtCommit = async () =>
        {
            if (transaction > 1)
            {
                atCommitOf(transaction - 1, other);
                return;
            }
            late = Task.Run(other);
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(late.IsCompleted, Is.False, "It has to wait, or it would decide by what is just changing.");
        };
    }

    [Test]
    public async Task While_a_link_confirms_the_address_the_directory_waits_and_keeps_nothing_that_the_link_needs()
    {
        var command = new BeforeCommand();
        await using var first = await _test.StartAsync(more: services => services.ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(command)));
        await using var second = await _test.StartAsync();
        _test.Directory.Set("1", "ada");
        await EnterAsync(second, "ada");
        await addLocalAsync("eve", isConfirmed: false);
        var token = await linkForAsync("eve");
        _test.Directory.Set("1", "ada", Address);

        // The link has locked its account by now, and does not have the address yet. If the directory took the address first and then wanted
        // this account, each would wait for the other.
        Task? late = null;
        command.Do(async () =>
        {
            late = Task.Run(() => EnterAsync(second, "ada"));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(late.IsCompleted, Is.False);
        }, "UPDATE", "ReservedEmailKey");
        Assert.That(await confirmAsync(first, token), Is.EqualTo(HttpStatusCode.NoContent), _test.Log.Text);
        await late!;
        Assert.That(await addressOfAsync("eve"), Is.EqualTo((Address, true)));
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(((string?)null, false)));
    }

    [Test]
    public async Task When_a_link_confirms_the_address_right_before_it_is_stored_the_link_wins()
    {
        await using var first = await _test.StartAsync(race: true);
        await using var second = await _test.StartAsync();
        _test.Directory.Set("1", "ada");
        await EnterAsync(first, "ada");
        await addLocalAsync("eve", isConfirmed: false);
        var token = await linkForAsync("eve");
        _test.Directory.Set("1", "ada", Address);
        // The directory has just seen that nobody has confirmed it.
        _test.Race.Action = async () => Assert.That(await confirmAsync(second, token), Is.EqualTo(HttpStatusCode.NoContent));
        await EnterAsync(first, "ada");
        Assert.That(await addressOfAsync("eve"), Is.EqualTo((Address, true)));
        Assert.That(await addressOfAsync("ada"), Is.EqualTo(((string?)null, false)));
        Assert.That(_test.Log.Text, Does.Contain(Warning));
    }

    [Test]
    public async Task A_link_to_a_new_password_never_goes_to_somebody_of_the_directory()
    {
        var mail = new TestMailServer { IsSet = true };
        await using var app = await _test.StartAsync(new() { ["HttpSettings:PublicUrl"] = "https://app.example.com" }, mail: mail);
        _test.Directory.Set("1", "ada", Address);
        await EnterAsync(app, "ada");
        await addLocalAsync("eve", isConfirmed: true, "eve@example.com");
        foreach (var name in new[] { Address, "ada", "eve" })
            foreach (var what in new[] { "password/forgot", "email/resend" })
            {
                using var answer = await app.PostAsync($"api/account/{what}", new { userNameOrEmail = name });
                Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), "strangers do not learn who has an account");
            }
        // Emails go one after the other, so those before the last one would be there too.
        Assert.That(() => mail.Sent.Select(m => (m.Kind, m.Mail.UserName)), Is.EqualTo([("reset", "eve")]).After(5000, 50));

        // Also not with a link from another time.
        var token = await linkForAsync("ada", AccountTokenPurpose.ResetPassword);
        using var reset = await app.PostAsync("api/account/password/reset", new { token, newPassword = "battery staple" });
        Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await using var db = _test.Database.Open();
        Assert.That(await db.Accounts.Where(a => a.UserName == "ada").Select(a => a.PasswordHash).SingleAsync(), Is.Null);
    }

    private async Task recheckAsync(WebApplication app, string cookie, int round, HttpStatusCode expected = HttpStatusCode.OK)
    {
        _test.Clock.Ahead = TimeSpan.FromMinutes(16 * round);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(expected), _test.Log.Text);
    }

    private async Task addLocalAsync(string name, bool isConfirmed, string email = Address)
    {
        var key = ComparisonForm.Of(email);
        var account = AccountsDatabase.NewAccount(name, key, isConfirmed ? key : null);
        account.Email = email;
        await _test.Database.AddAsync(account);
    }

    /// <summary>The token of a link that was sent to the address of the account.</summary>
    private async Task<string> linkForAsync(string userName, AccountTokenPurpose purpose = AccountTokenPurpose.ConfirmEmail)
    {
        await using var app = await _test.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var account = await scope.ServiceProvider.GetRequiredService<IAccountsDbContext>().Accounts.SingleAsync(a => a.UserName == userName);
        return await scope.ServiceProvider.GetRequiredService<IAccountTokenService>().CreateAsync(account.Id, purpose, account.EmailKey, default);
    }

    private static async Task<HttpStatusCode> confirmAsync(WebApplication app, string token)
    {
        using var answer = await app.PostAsync("api/account/email/confirm", new { token });
        return answer.StatusCode;
    }

    private async Task<(string? Email, bool IsConfirmed)> addressOfAsync(string userName)
    {
        await using var db = _test.Database.Open();
        var account = await db.Accounts.SingleAsync(a => a.UserName == userName);
        Assert.That(account.EmailKey, Is.EqualTo(account.Email == null ? null : ComparisonForm.Of(account.Email)));
        return (account.Email, account.EmailKey != null && account.ReservedEmailKey == account.EmailKey);
    }
}
