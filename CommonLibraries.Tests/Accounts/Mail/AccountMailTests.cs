using System.Net;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.Accounts.Services.Mail;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Mail;

/// <summary>Links in emails, new passwords and new addresses on each engine. The others than SQLite run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class AccountMailTests(DatabaseEngine engine)
{
    private const string Password = "correct horse";
    private const string NewPassword = "battery staple";
    private const string Address = "https://shop.example.com/app";

    private AccountsDatabase _database = null!;
    private TestMailServer _mail = null!;
    private TestClock _clock = null!;
    private TestLog _log = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public void Start() => (_database, _mail, _clock, _log) = (new AccountsDatabase(engine), new TestMailServer { IsSet = true }, new TestClock(), new TestLog());

    [TearDown]
    public async Task Stop()
    {
        await _database.DisposeAsync();
        _log.Dispose();
    }

    [Test]
    public async Task Whoever_registers_confirms_the_address_before_the_first_login()
    {
        await using var app = await start(new() { ["Local:RequireConfirmedEmail"] = "true" });
        using var registered = await app.PostAsync("api/account/register", new { userName = "ada", email = "Ada@example.com", password = Password });
        Assert.That(registered.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.That(registered.Headers.Contains("Set-Cookie"), Is.False);
        Assert.That(await signIn(app, "ada", Password), Is.EqualTo(HttpStatusCode.Forbidden));

        var token = await tokenOf("confirm", "Ada@example.com", "ada");
        Assert.That(await post(app, "email/confirm", new { token }), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await post(app, "email/confirm", new { token }), Is.EqualTo(HttpStatusCode.BadRequest), "works once");
        Assert.That(await signIn(app, "ada", Password), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task The_address_belongs_to_whoever_confirms_it_first()
    {
        await using var app = await start();
        var (ada, ben) = (await add("ada", "same@example.com"), await add("ben", "SAME@example.com"));
        Assert.That(await post(app, "email/resend", new { userNameOrEmail = "same@example.com" }), Is.EqualTo(HttpStatusCode.NoContent));
        var (adas, bens) = (await tokenOf("confirm", "same@example.com", "ada"), await tokenOf("confirm", "SAME@example.com", "ben"));
        Assert.That(await post(app, "email/confirm", new { token = adas }), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await post(app, "email/confirm", new { token = bens }), Is.EqualTo(HttpStatusCode.BadRequest));
        await using var db = _database.Open();
        Assert.That((await db.Accounts.SingleAsync(a => a.Id == ada.Id)).ReservedEmailKey, Is.EqualTo(ComparisonForm.Of("same@example.com")));
        Assert.That((await db.Accounts.SingleAsync(a => a.Id == ben.Id)).Email, Is.Null);

        // Somebody who registers with it now cannot confirm it, and gets no link.
        await add("eve", "same@example.com");
        Assert.That(await post(app, "email/resend", new { userNameOrEmail = "eve" }), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await post(app, "password/forgot", new { userNameOrEmail = "same@example.com" }), Is.EqualTo(HttpStatusCode.NoContent));
        await tokenOf("reset", "same@example.com", "ada");
        Assert.That(_mail.Sent.Where(m => m.Mail.UserName == "eve"), Is.Empty);
    }

    [Test]
    public async Task A_reset_sets_the_password_ends_the_sessions_and_proves_the_address()
    {
        await using var app = await start();
        var ada = await add("ada", "ada@example.com");
        // Whoever registered with a strange address may have linked a login of their own.
        await _database.AddAsync(new AccountLogin { AccountId = ada.Id, Provider = "google", Issuer = "i", Subject = "s", IdentityKey = AccountLogin.IdentityKeyOf("google", "i", "s") });
        var cookie = await app.SignInAsync(ada.Id);
        for (var i = 0; i < 6; i++)
            await signIn(app, "ada", "I have forgotten it");
        using (var forged = await app.SendJsonAsync(HttpMethod.Post, "api/account/password/forgot", new { userNameOrEmail = "ada" }, host: "evil.example.com"))
            Assert.That(forged.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var token = await tokenOf("reset", "ada@example.com", "ada");

        Assert.That(await post(app, "password/reset", new { token, newPassword = "short" }), Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await post(app, "email/confirm", new { token }), Is.EqualTo(HttpStatusCode.BadRequest), "for another purpose");
        Assert.That(await post(app, "password/reset", new { token, newPassword = NewPassword }), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await signIn(app, "ada", NewPassword), Is.EqualTo(HttpStatusCode.OK), "at once, in spite of the wrong ones before");
        Assert.That(await signIn(app, "ada", Password), Is.EqualTo(HttpStatusCode.BadRequest));
        await using var db = _database.Open();
        Assert.That((await db.Accounts.SingleAsync()).ReservedEmailKey, Is.EqualTo(ComparisonForm.Of("ada@example.com")));
        Assert.That(await db.AccountLogins.AnyAsync(), Is.False);
    }

    [Test]
    public async Task One_token_used_many_times_at_once_works_once()
    {
        await using var first = await start();
        await using var second = await start();
        await add("ada", "ada@example.com");
        await post(first, "password/forgot", new { userNameOrEmail = "ada" });
        var token = await tokenOf("reset", "ada@example.com", "ada");
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            post(i % 2 == 0 ? first : second, "password/reset", new { token, newPassword = $"{NewPassword} {i}" })));
        Assert.That(answers.Select(a => (int)a).Order(), Is.EqualTo([204, .. Enumerable.Repeat(400, 5)]));
    }

    [Test]
    public async Task A_link_ends_with_time_with_a_new_address_and_with_a_new_password([Values("time", "address", "password")] string reason)
    {
        await using var app = await start();
        var ada = await add("ada", "ada@example.com");
        await post(app, "password/forgot", new { userNameOrEmail = "ada" });
        var token = await tokenOf("reset", "ada@example.com", "ada");
        var cookie = await app.SignInAsync(ada.Id);
        if (reason == "time")
            _clock.Ahead = TimeSpan.FromMinutes(61);
        else if (reason == "address")
        {
            // Also when the old address comes back.
            await change("email", new { email = "new@example.com", password = Password });
            await change("email", new { email = "ada@example.com", password = Password });
        }
        else
            await change("password", new { newPassword = NewPassword, password = Password });
        Assert.That(await post(app, "password/reset", new { token, newPassword = "another password" }), Is.EqualTo(HttpStatusCode.BadRequest));

        async Task change(string what, object body)
        {
            using var changed = await app.SendJsonAsync(HttpMethod.Put, $"api/account/{what}", body, cookie);
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        }
    }

    [Test]
    public async Task The_answer_does_not_tell_whether_there_is_an_account()
    {
        await using var app = await start();
        await add("ada", "ada@example.com");
        var strange = AccountsDatabase.NewAccount("google-user", ComparisonForm.Of("g@example.com"));
        (strange.Email, strange.Source) = ("g@example.com", AccountSource.OAuth);
        await _database.AddAsync(strange);
        foreach (var name in new[] { "nobody", "nobody@example.com", "g@example.com", "ada" })
            using (var answer = await app.PostAsync("api/account/password/forgot", new { userNameOrEmail = name }))
            {
                Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
                Assert.That(await answer.Content.ReadAsStringAsync(), Is.Empty);
            }
        // The last one was sent, so the others would have been too.
        await tokenOf("reset", "ada@example.com", "ada");
        Assert.That(_mail.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_address_of_many_accounts_gets_at_most_five_emails()
    {
        await using var app = await start();
        // The oldest comes last in the order of the database: by its key, a stranger could push it out with accounts made later.
        var names = Enumerable.Range(0, 7).Select(i => $"user{i}").OrderByDescending(ComparisonForm.Of, StringComparer.Ordinal).ToArray();
        foreach (var name in names)
            await add(name, "same@example.com");
        await using (var db = _database.Open())
            foreach (var (i, name) in names.Index())
                await db.Accounts.Where(a => a.UserName == name).ExecuteUpdateAsync(set => set.SetProperty(a => a.Created, a => a.Created.AddDays(i)));
        await post(app, "password/forgot", new { userNameOrEmail = "same@example.com" });
        await add("last", "last@example.com");
        await post(app, "password/forgot", new { userNameOrEmail = "last" });
        await tokenOf("reset", "last@example.com", "last");
        Assert.That(_mail.Sent.Select(m => m.Mail.UserName), Is.EqualTo([.. names.Take(5), "last"]));
    }

    [Test]
    public async Task Whoever_takes_the_address_of_somebody_else_gets_an_explanation_there([Values("change", "register", "resend")] string how)
    {
        await using var app = await start(new() { ["Local:RequireConfirmedEmail"] = "true" });
        await add("ada", "Ada@example.com", confirmed: true);
        var ben = how == "register" ? null : await add("ben", how == "resend" ? "ada@example.com" : "ben@example.com");
        // The answers are those that everybody gets, or strangers could ask who has an account.
        if (how == "register")
            Assert.That(await post(app, "register", new { userName = "ben", email = "ada@example.com", password = Password }), Is.EqualTo(HttpStatusCode.Accepted));
        else if (how == "resend")
            Assert.That(await post(app, "email/resend", new { userNameOrEmail = "ben" }), Is.EqualTo(HttpStatusCode.NoContent));
        else
        {
            using var changed = await app.SendJsonAsync(HttpMethod.Put, "api/account/email", new { email = "ada@example.com", password = Password },
                await app.SignInAsync(ben!.Id));
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        }
        Assert.That(() => _mail.Sent, Has.Count.EqualTo(1).After(5000, 50));
        // The other name was typed by whoever asked, so it is not in the email.
        Assert.That(_mail.Sent.Single(), Is.EqualTo(("taken", new AccountMail("Ada@example.com", "ada", "ada", Address))));
        Assert.That(_log.Text, Does.Contain("cannot confirm its email address").And.Not.Contain("ada@example.com").IgnoreCase);

        // Once ada has another address, ben can have this one.
        await using (var db = _database.Open())
            await db.Accounts.Where(a => a.UserName == "ada").ExecuteUpdateAsync(set => set.SetProperty(a => a.ReservedEmailKey, (string?)null)
                .SetProperty(a => a.EmailKey, (string?)null).SetProperty(a => a.Email, (string?)null));
        await post(app, "email/resend", new { userNameOrEmail = "ben" });
        await tokenOf("confirm", "ada@example.com", "ben");
    }

    [Test]
    public async Task Emails_have_a_limit()
    {
        await using var app = await start(new() { ["Limits:MaxRequestsPerClient"] = "2" });
        Assert.That(await post(app, "password/forgot", new { userNameOrEmail = "ada" }), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await post(app, "email/resend", new { userNameOrEmail = "ada" }), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await post(app, "password/forgot", new { userNameOrEmail = "ada" }), Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(await post(app, "email/resend", new { userNameOrEmail = "ada" }), Is.EqualTo(HttpStatusCode.TooManyRequests));
        _clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await post(app, "email/resend", new { userNameOrEmail = "ada" }), Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task An_email_that_cannot_be_sent_does_not_undo_the_account()
    {
        await using var app = await start();
        _mail.Fails = true;
        Assert.That(await post(app, "register", new { userName = "ada", email = "ada@example.com", password = Password }), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(() => _log.Text, Does.Contain("Warning: An email for ConfirmEmail was not sent").After(5000, 50));
        Assert.That(_log.Text, Does.Not.Contain("token=").And.Not.Contain("ada@example.com"));
        _mail.Fails = false;
        await post(app, "email/resend", new { userNameOrEmail = "ada" });
        await tokenOf("confirm", "ada@example.com", "ada");
    }

    [Test]
    public async Task Without_emails_there_is_no_reset()
    {
        _mail.IsSet = false;
        await using var app = await start();
        Assert.That(await post(app, "password/forgot", new { userNameOrEmail = "ada" }), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await post(app, "email/resend", new { userNameOrEmail = "ada" }), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await post(app, "register", new { userName = "ada", email = "ada@example.com", password = Password }), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_new_password_needs_the_old_one_and_ends_the_other_sessions()
    {
        await using var app = await start();
        var ada = await add("ada", "ada@example.com");
        var (here, there) = (await app.SignInAsync(ada.Id), await app.SignInAsync(ada.Id));
        using var wrong = await app.SendJsonAsync(HttpMethod.Put, "api/account/password", new { password = "a wrong one", newPassword = NewPassword }, here);
        Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), "401 would say that the session has ended");
        await using var db = _database.Open();
        Assert.That(await db.AccountAttempts.CountAsync(), Is.EqualTo(1), "counts as a failed login");

        using var changed = await app.SendJsonAsync(HttpMethod.Put, "api/account/password", new { password = Password, newPassword = NewPassword }, here);
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await app.StatusOfAsync("test/member", AccountsTestApp.CookieOf(changed)), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await app.StatusOfAsync("test/member", here), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await app.StatusOfAsync("test/member", there), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await signIn(app, "ada", NewPassword), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_new_address_has_to_be_confirmed_and_the_same_one_stays_confirmed()
    {
        await using var app = await start();
        var ada = await add("ada", "ada@example.com", confirmed: true);
        var cookie = await app.SignInAsync(ada.Id);
        Assert.That(await change("ada@example.com", "a wrong one"), Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await change("ADA@example.com", Password), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await me(), Does.Contain("\"email\":\"ADA@example.com\",\"emailConfirmed\":true"));
        Assert.That(await change("new@example.com", Password), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await me(), Does.Contain("\"email\":\"new@example.com\",\"emailConfirmed\":false"));
        await post(app, "email/confirm", new { token = await tokenOf("confirm", "new@example.com", "ada") });
        Assert.That(await me(), Does.Contain("\"emailConfirmed\":true"));

        async Task<HttpStatusCode> change(string email, string password)
        {
            using var answer = await app.SendJsonAsync(HttpMethod.Put, "api/account/email", new { email, password }, cookie);
            return answer.StatusCode;
        }

        async Task<string> me() => await (await app.SendAsync(HttpMethod.Get, "api/account/me", cookie)).Content.ReadAsStringAsync();
    }

    private async Task<WebApplication> start(Dictionary<string, string?>? settings = null)
    {
        var app = await AccountsTestApp.StartAsync(_database, new(settings ?? []) { ["HttpSettings:PublicUrl"] = Address }, "203.0.113.7", _mail, log: _log,
            builder: b => b.Services.AddSingleton<TimeProvider>(_clock));
        await using var db = _database.Open();
        if (!await db.AccountStates.AnyAsync(s => s.Name == AccountState.SetupDone))
            await _database.AddAsync(new AccountState { Name = AccountState.SetupDone });
        return app;
    }

    private async Task<Account> add(string name, string email, bool confirmed = false)
    {
        var key = ComparisonForm.Of(email);
        var account = AccountsDatabase.NewAccount(name, key, confirmed ? key : null);
        (account.Email, account.PasswordHash) = (email, Passwords.Hash(Password));
        await _database.AddAsync(account);
        return account;
    }

    /// <summary>Waits for an email, and takes the token from its link.</summary>
    private async Task<string> tokenOf(string kind, string email, string userName)
    {
        var page = $"{Address}/{(kind == "reset" ? "reset-password" : "confirm-email")}?token=";
        for (var i = 0; i < 100; i++, await Task.Delay(50))
            if (_mail.Sent.LastOrDefault(m => m.Kind == kind && m.Mail.Email == email && m.Mail.UserName == userName).Mail is { } mail)
            {
                Assert.That(mail.Link, Does.StartWith(page));
                return mail.Link[page.Length..];
            }
        throw new TimeoutException($"No email came. The log: {_log.Text}");
    }

    private static async Task<HttpStatusCode> post(WebApplication app, string path, object body)
    {
        using var answer = await app.PostAsync($"api/account/{path}", body);
        return answer.StatusCode;
    }

    private static Task<HttpStatusCode> signIn(WebApplication app, string userName, string password) => post(app, "login", new { userName, password });
}
