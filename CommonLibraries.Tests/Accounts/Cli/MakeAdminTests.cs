using System.Net;
using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Local;
using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Tests.Accounts.Cli;

/// <summary>The command that brings an administrator back, on each engine. The others than SQLite run with the live tests.</summary>
[NonParallelizable]
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class MakeAdminTests(DatabaseEngine engine)
{
    private const string Password = "correct horse";
    private const string Made = "ada is an administrator now. An application that is running knows it from the next request on.\n";

    private readonly Dictionary<string, string?> _settings = [];
    private AccountsDatabase _database = null!;
    private TestLog _log = null!;
    private StringWriter _output = null!;
    private TextWriter _console = null!;

    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [SetUp]
    public async Task Start()
    {
        _settings.Clear();
        (_database, _log) = (new AccountsDatabase(engine, inFile: true), new TestLog());
        await _database.MigrateAsync();
        (_console, _output) = (Console.Out, new StringWriter { NewLine = "\n" });
        Console.SetOut(_output);
    }

    [TearDown]
    public async Task Stop()
    {
        Console.SetOut(_console);
        await _output.DisposeAsync();
        await _database.DisposeAsync();
        _log.Dispose();
    }

    [Test]
    public async Task A_running_application_knows_it_at_the_next_request()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        var ada = await _database.AddAccountAsync("ada", "StockReader");
        var cookie = await app.SignInAsync(ada.Id);
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await runAsync("ADA"), Is.Zero, _log.Text);
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await eventsAsync(), Is.EqualTo(["MadeAdministrator nobody [SuperAdmin]"]));
    }

    [Test]
    public async Task Before_the_first_start_it_works_too_and_closes_the_setup()
    {
        await addWithPasswordAsync();
        Assert.That(await runAsync("ada"), Is.Zero, _log.Text);
        Assert.That(_output.ToString(), Is.EqualTo(Made));
        await using var app = await AccountsTestApp.StartAsync(_database);
        using var setup = await app.PostAsync("api/account/setup", new { userName = "eve", password = Password });
        Assert.That(setup.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await using var db = _database.Open();
        Assert.That(await db.AccountStates.Select(s => s.Name).OrderBy(n => n).ToArrayAsync(),
            Is.EqualTo([AccountState.Administrators, AccountState.SetupDone]));
    }

    [Test]
    public async Task The_first_administrator_can_come_at_the_same_moment()
    {
        await addWithPasswordAsync();
        var race = new BeforeTransaction();
        await using var app = await AccountsTestApp.StartAsync(_database, builder: b => b.Services
            .ConfigureDbContext<AccountsTestDbContext>(o => o.AddInterceptors(race)));
        Task<int>? late = null;
        race.AtCommit = async () =>
        {
            late = Task.Run(() => runAsync("ada"));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.That(late.IsCompleted, Is.False, "It waits, and then finds the setup done.");
        };
        using var setup = await app.PostAsync("api/account/setup", new { userName = "eve", password = Password });
        Assert.That(setup.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await late!, Is.Zero, _log.Text);
        await using var db = _database.Open();
        Assert.That(await db.AccountPermissions.CountAsync(p => p.Permission == "SuperAdmin"), Is.EqualTo(2));
    }

    [Test]
    public async Task Nobody_becomes_an_administrator_twice()
    {
        await addWithPasswordAsync();
        await runAsync("ada");
        _output.GetStringBuilder().Clear();
        Assert.That(await runAsync("ada"), Is.Zero);
        Assert.That(_output.ToString(), Is.EqualTo("ada was an administrator already.\n"));
        Assert.That(await eventsAsync(), Is.EqualTo(["MadeAdministrator nobody [SuperAdmin]"]));
    }

    [Test]
    public async Task A_name_that_somebody_wrote_in_another_case_is_the_same_permission()
    {
        await _database.AddAccountAsync("ada", "superadmin");
        Assert.That(await runAsync("ada"), Is.Zero, _log.Text);
        Assert.That(_output.ToString(), Does.StartWith("ada was an administrator already.\n"));
    }

    [Test]
    public async Task A_link_from_before_does_not_open_the_account_any_more()
    {
        var ada = await addWithPasswordAsync();
        await _database.AddAsync(new AccountToken
        {
            Hash = Sha256Hex.Of("handed over"),
            Purpose = AccountTokenPurpose.ResetPassword,
            AccountId = ada.Id,
            Ends = DateTime.UtcNow.AddHours(1)
        });
        Assert.That(await runAsync("ada"), Is.Zero, _log.Text);
        await using var db = _database.Open();
        Assert.That(await db.AccountTokens.Select(t => t.Used).SingleAsync(), Is.Not.Null);
    }

    [Test]
    public async Task A_disabled_account_is_enabled_only_on_request()
    {
        var ada = await addWithPasswordAsync();
        await using var db = _database.Open();
        await db.Accounts.ExecuteUpdateAsync(set => set.SetProperty(a => a.Disabled, true));
        Assert.That(await runAsync("ada"), Is.EqualTo(2));
        Assert.That(_log.Text, Does.Contain("The account ada is disabled, so nothing was changed. Add --enable to enable it too."));
        Assert.That(await db.AccountPermissions.AnyAsync() || await db.AccountStates.AnyAsync(s => s.Name == AccountState.SetupDone), Is.False);

        Assert.That(await runAsync("ada", "--enable"), Is.Zero, _log.Text);
        Assert.That(_output.ToString(), Is.EqualTo($"ada was disabled and is enabled now.\n{Made}"));
        Assert.That(await db.Accounts.Where(a => a.Id == ada.Id).Select(a => a.Disabled).SingleAsync(), Is.False);
        Assert.That(await eventsAsync(), Is.EqualTo(["Enabled nobody []", "MadeAdministrator nobody [SuperAdmin]"]));
    }

    [Test]
    public async Task It_says_when_the_login_of_the_account_is_switched_off([Values] bool withGoogle)
    {
        var ada = await addWithPasswordAsync();
        if (withGoogle)
            await _database.AddAsync(new AccountLogin { AccountId = ada.Id, Provider = "google", Issuer = "i", Subject = "s", IdentityKey = "1" });
        _settings["LoginSettings:Local:Enabled"] = "false";
        _settings["LoginSettings:OAuthSettings:Google:Enabled"] = "true";
        _settings["LoginSettings:OAuthSettings:Google:AppId"] = "shop";
        _settings["LoginSettings:OAuthSettings:Google:AppSecret"] = "not a real one";
        Assert.That(await runAsync("ada"), Is.Zero, _log.Text);
        Assert.That(_output.ToString(), Is.EqualTo(withGoogle ? Made : Made + "The user cannot sign in with the settings as they are: " +
            "LoginSettings:Local:Enabled is off. Switch it on and start the application again.\n"));
    }

    [TestCase("There is no account with the user name 'eve'", "eve")]
    [TestCase("give one user name. One with spaces needs quotation marks", "ada", "lovelace")]
    public async Task Without_such_an_account_nothing_changes(string expected, params string[] name)
    {
        await addWithPasswordAsync();
        Assert.That(await runAsync(name), Is.EqualTo(2));
        Assert.That(_log.Text, Does.Contain(expected));
        await using var db = _database.Open();
        Assert.That(await db.AccountPermissions.AnyAsync(), Is.False);
    }

    [Test]
    public void The_name_is_needed() => Assert.That(parse("accounts", "make-admin").Result, Is.EqualTo(CliParseResultType.CliError));

    private static CliParseResult parse(params string[] args) => CliHelper.Parse(args, options => options.AddAccountsCliOptions());

    // The services of an application that is built and not started, as when a command runs.
    private async Task<int> runAsync(params string[] args)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(_settings);
        builder.Logging.ClearProviders().AddProvider(_log);
        builder.Services.Common().AddBaseServices();
        builder.Services.AddDbContext<AccountsTestDbContext>(_database.Configure);
        builder.Services.AddSingleton<BrokenAudit>().AddScoped<IAccountEvents, LastingAudit>();
        builder.Services.Common().AddAccounts<TestError, AccountsTestDbContext, TestPermission>(builder.Configuration, AccountsTestApp.Name,
            AccountsTestApp.MapError, TestPermissionTree.Tree);
        await using var app = builder.Build();
        return await parse(["accounts", "make-admin", .. args]).CliAction!(app.Services);
    }

    private async Task<Account> addWithPasswordAsync()
    {
        var ada = AccountsDatabase.NewAccount("ada");
        ada.PasswordHash = Passwords.Hash(Password);
        await _database.AddAsync(ada);
        return ada;
    }

    private async Task<string[]> eventsAsync()
    {
        await using var db = _database.Open();
        return [.. (await db.AuditLines.Select(l => l.Text).ToArrayAsync()).Order(StringComparer.Ordinal)];
    }
}
