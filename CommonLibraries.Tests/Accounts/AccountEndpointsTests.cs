using System.Net;
using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Database;
using CommonLibraries.AspNetCore.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts;

/// <summary>Fails with an error of the accounts, and with the same error of the application itself.</summary>
[ApiController]
[Route("account-errors")]
public class AccountErrorsController(IServiceProvider services) : ControllerBase
{
    [HttpGet("library")]
    public string GetLibrary() => throw services.GetRequiredService<IAccountErrors>().Create(AccountError.NotAllowed, "No", new { Id = 5 });

    [HttpGet("application")]
    public string GetApplication() => throw new AppException<TestError>(TestError.InvalidInput, new { Id = 5 }, "No", 403);
}

public class AccountEndpointsTests
{
    private AccountsDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AccountsDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task Without_settings_there_are_local_accounts_and_an_open_setup()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        Assert.That(await methodsOf(app), Is.EqualTo(
            """{"local":true,"directory":false,"windows":false,"providers":[],"registrationOpen":false,"passwordResetByMail":false,"setupOpen":true}"""));
    }

    [Test]
    public async Task After_the_setup_visitors_can_register()
    {
        await finishSetup();
        await using var app = await AccountsTestApp.StartAsync(_database);
        Assert.That(await methodsOf(app), Does.Contain("\"registrationOpen\":true").And.Contain("\"setupOpen\":false"));
    }

    [Test]
    public async Task Registration_can_be_switched_off()
    {
        await finishSetup();
        await using var app = await AccountsTestApp.StartAsync(_database, new() { ["Local:AllowRegistration"] = "false" });
        Assert.That(await methodsOf(app), Does.Contain("\"registrationOpen\":false"));
    }

    [Test]
    public async Task Without_local_accounts_there_is_no_setup()
    {
        await using var app = await AccountsTestApp.StartAsync(_database, new()
        {
            ["Local:Enabled"] = "false",
            ["OAuthSettings:Google:Enabled"] = "true",
            ["OAuthSettings:Google:AppId"] = "id",
            ["OAuthSettings:Google:AppSecret"] = "hidden",
            ["HttpSettings:PublicUrl"] = "https://app.example.com"
        }, mail: new TestMailServer { IsSet = true });
        Assert.That(await methodsOf(app), Is.EqualTo(
            """{"local":false,"directory":false,"windows":false,"providers":["google"],"registrationOpen":false,"passwordResetByMail":false,"setupOpen":false}"""));
    }

    [Test]
    public async Task A_password_can_be_reset_while_emails_can_be_sent()
    {
        var mail = new TestMailServer { IsSet = true };
        await using var app = await AccountsTestApp.StartAsync(_database,
            new() { ["HttpSettings:PublicUrl"] = "https://app.example.com" }, mail: mail);
        Assert.That(await methodsOf(app), Does.Contain("\"passwordResetByMail\":true"));
        mail.IsSet = false;
        Assert.That(await methodsOf(app), Does.Contain("\"passwordResetByMail\":false"));
    }

    [Test]
    public async Task A_mail_server_that_comes_later_needs_an_address_for_the_links_too()
    {
        var mail = new TestMailServer();
        await using var app = await AccountsTestApp.StartAsync(_database, mail: mail);
        mail.IsSet = true;
        Assert.That(await methodsOf(app), Does.Contain("\"passwordResetByMail\":false"));
    }

    [Test]
    public async Task The_answer_is_not_stored_by_browsers_and_proxies()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        using var client = app.GetTestClient();
        Assert.That((await client.GetAsync("api/account/methods")).Headers.CacheControl?.NoStore, Is.True);
    }

    [Test]
    public async Task An_error_looks_like_one_of_the_application()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        using var client = app.GetTestClient();
        var (library, application) = (await client.GetAsync("account-errors/library"), await client.GetAsync("account-errors/application"));
        Assert.That(library.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(library.Content.Headers.ContentType, Is.EqualTo(application.Content.Headers.ContentType));
        var body = await AccountsTestApp.ErrorOfAsync(library);
        Assert.That(body, Is.EqualTo(await AccountsTestApp.ErrorOfAsync(application)).And.Contain("InvalidInput"), "with the code that the application chose");
    }

    [Test]
    public async Task The_endpoints_use_the_filters_of_the_application()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        await using (var db = _database.Open())
            await db.Database.ExecuteSqlAsync($"DROP TABLE AccountStates");
        using var client = app.GetTestClient();
        var (library, application) = (await client.GetAsync("api/account/methods"), await client.GetAsync("filters/broken"));
        Assert.That(library.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(await AccountsTestApp.ErrorOfAsync(library), Is.EqualTo(await AccountsTestApp.ErrorOfAsync(application)).And.Contain("Something went wrong"));
    }

    [TestCase("""{"userName":"ad","password":"correct horse","email":"a@example.com"}""")]
    [TestCase("""{"userName":"ada lovelace","password":"correct horse","email":"a@example.com"}""")]
    [TestCase("""{"userName":"ada@example.com","password":"correct horse","email":"a@example.com"}""")]
    [TestCase("""{"userName":"ada","password":"too short","email":"a@example.com"}""")]
    [TestCase("""{"userName":"ada","password":"correct horse","email":"Eve <a@example.com>"}""")]
    [TestCase("""{"userName":"ada","password":"correct horse","email":"a@example.com,b@example.com"}""")]
    [TestCase("""{"userName":"ada","password":"correct horse"}""")]
    [TestCase("""{"userName":"ada\ud800","password":"correct horse","email":"a@example.com"}""")]
    [TestCase("{")]
    [TestCase("")]
    public async Task Input_that_does_not_fit_is_refused_also_when_the_application_does_not_check_it(string body)
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        app.Services.GetRequiredService<RequestFilterSettings>().HandleInvalidInput = null;
        using var refused = await app.PostAsync("api/account/register", body);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await AccountsTestApp.ErrorOfAsync(refused), Does.Contain("The input is not valid"));
    }

    [Test]
    public async Task An_application_that_only_references_the_library_has_no_such_endpoints()
    {
        await using var app = await TestApp.StartAsync(b =>
        {
            b.AddTestControllers();
            // As ASP.NET Core does by itself for a project that the application references.
            b.Services.AddControllers().AddApplicationPart(typeof(IAccountsDbContext).Assembly);
        }, a => a.MapControllers());
        using var client = app.GetTestClient();
        Assert.That((await client.GetAsync("api/account/methods")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private static async Task<string> methodsOf(WebApplication app)
    {
        using var client = app.GetTestClient();
        return await client.GetStringAsync("api/account/methods");
    }

    private async Task finishSetup()
    {
        await _database.MigrateAsync();
        await using var db = _database.Open();
        db.AccountStates.Add(new AccountState { Name = AccountState.SetupDone, Changed = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }
}
