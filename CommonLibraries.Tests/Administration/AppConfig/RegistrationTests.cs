using System.Net;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace CommonLibraries.Tests.Administration.AppConfig;

/// <summary>Administrators decide on the app configuration page whether visitors can make an account.</summary>
public class RegistrationTests
{
    private const string AllowRegistration = "LoginSettings:Local:AllowRegistration";

    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AdministrationDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task Closed_on_one_node_it_is_closed_on_the_others()
    {
        await using var first = await AppConfigTestApp.StartAsync(_database);
        await using var second = await AppConfigTestApp.StartAsync(_database, sync: true);
        var cookie = await first.SignInAdministratorAsync(_database);
        await _database.AddAsync(new AccountState { Name = AccountState.SetupDone });
        Assert.That((await isOpenAsync(first), await isOpenAsync(second)), Is.EqualTo((true, true)));

        await first.SaveAsync(cookie, new() { [AllowRegistration] = false });
        Assert.That(await isOpenAsync(first), Is.False);
        for (var i = 0; await isOpenAsync(second); i++)
        {
            Assert.That(i, Is.LessThan(200), "the second node has the new value");
            await Task.Delay(100);
        }
        using var response = await second.PostAsync("api/account/register", new { userName = "sam", email = "sam@example.com", password = "a long password 1" });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await _database.AppConfigAuditAsync()).Single(), Does.Contain(AllowRegistration).And.Contain("\"old\":true,\"new\":false"));
    }

    [Test]
    public async Task The_log_of_the_next_start_says_so()
    {
        await _database.StoreAsync((AllowRegistration, "false"));
        using var log = new TestLog();
        await using var app = await AppConfigTestApp.StartAsync(_database, log: log);
        Assert.That(log.Text, Does.Contain("Registration is closed"));
    }

    [Test]
    public async Task Without_a_password_login_the_page_does_not_have_it()
    {
        await using var app = await AppConfigTestApp.StartAsync(_database, new()
        {
            ["LoginSettings:Local:Enabled"] = "false",
            ["LoginSettings:OAuthSettings:Google:Enabled"] = "true",
            ["LoginSettings:OAuthSettings:Google:AppId"] = "id",
            ["LoginSettings:OAuthSettings:Google:AppSecret"] = "invented"
        });
        var page = await app.SettingsAsync(await app.SignInAdministratorAsync(_database));
        Assert.That(page["groups"]!.AsArray().Select(g => (string)g!["name"]!), Has.None.StartsWith("LoginSettings"));
    }

    private static async Task<bool> isOpenAsync(WebApplication app)
    {
        using var response = await app.SendAsync(HttpMethod.Get, "api/account/methods");
        return (bool)JsonNode.Parse(await response.Content.ReadAsStringAsync())!["registrationOpen"]!;
    }
}
