using System.Net;
using System.Security.Claims;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Accounts.Authorization;

/// <summary>The application has permissions that the library does not know: StockReader, and StockAdmin, which includes others.</summary>
public class PermissionTests
{
    private AccountsDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AccountsDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [TestCase("", "Public")]
    [TestCase("StockReader", "Public StockReader")]
    [TestCase("stockreader", "Public StockReader", Description = "somebody wrote it into the table by hand")]
    [TestCase("StockAdmin", "Public StockAdmin StockReader AuditReader")]
    [TestCase("UserAdmin StockReader", "Public StockReader UserReader UserAdmin")]
    [TestCase("SuperAdmin", "Public StockAdmin StockReader UserReader UserAdmin AuditReader SuperAdmin")]
    public async Task A_permission_opens_its_endpoint_those_it_includes_and_no_others(string given, string open)
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        var cookie = await signInAsync(app, given);
        var opened = new List<string>();
        foreach (var permission in Enum.GetNames<TestPermission>())
        {
            var status = await app.StatusOfAsync($"test/needs/{permission}", cookie);
            Assert.That(status, Is.AnyOf(HttpStatusCode.OK, HttpStatusCode.Forbidden));
            if (status == HttpStatusCode.OK)
                opened.Add(permission);
            Assert.That(await app.StatusOfAsync($"test/needs/{permission}"), Is.EqualTo(HttpStatusCode.Unauthorized));
        }
        Assert.That(string.Join(' ', opened), Is.EqualTo(open));
        using var asked = await app.SendAsync(HttpMethod.Get, "test/asks", cookie);
        Assert.That(await asked.Content.ReadAsStringAsync(), Is.EqualTo(opened.Contains("StockReader") ? "true" : "false"));
    }

    [Test]
    public async Task The_list_has_every_permission_with_all_that_it_includes()
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        using var response = await app.SendAsync(HttpMethod.Get, "api/account/permissions", await signInAsync(app, "UserReader"));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("[" +
            """{"name":"Public","includes":[]},""" +
            """{"name":"StockAdmin","includes":["Public","StockReader","AuditReader"]},""" +
            """{"name":"StockReader","includes":["Public"]},""" +
            """{"name":"UserReader","includes":["Public"]},""" +
            """{"name":"UserAdmin","includes":["Public","UserReader"]},""" +
            """{"name":"AuditReader","includes":["Public"]},""" +
            """{"name":"SuperAdmin","includes":["Public","StockAdmin","StockReader","UserReader","UserAdmin","AuditReader"]}""" + "]"));
    }

    [TestCase(null, HttpStatusCode.Unauthorized)]
    [TestCase("StockAdmin", HttpStatusCode.Forbidden)]
    [TestCase("UserAdmin", HttpStatusCode.OK)]
    public async Task Only_those_who_may_see_the_accounts_see_the_list(string? given, HttpStatusCode status)
    {
        await using var app = await AccountsTestApp.StartAsync(_database);
        var cookie = given == null ? null : await signInAsync(app, given);
        Assert.That(await app.StatusOfAsync("api/account/permissions", cookie), Is.EqualTo(status));
    }

    [Test]
    public async Task A_change_counts_at_the_next_request_on_every_server()
    {
        // Longer than the test, so nothing is read again only because time has passed.
        var settings = new Dictionary<string, string?> { ["SessionCheckInterval"] = "01:00:00" };
        await using var one = await AccountsTestApp.StartAsync(_database, settings);
        await using var other = await AccountsTestApp.StartAsync(_database, settings);
        var ada = await _database.AddAccountAsync();
        var cookie = await one.SignInAsync(ada.Id);
        await expectAsync(HttpStatusCode.Forbidden);

        await _database.AddAsync(new AccountPermission { AccountId = ada.Id, Permission = "StockAdmin" });
        await expectAsync(HttpStatusCode.OK);

        await using (var db = _database.Open())
            await db.AccountPermissions.ExecuteDeleteAsync();
        await expectAsync(HttpStatusCode.Forbidden);

        async Task expectAsync(HttpStatusCode status)
        {
            foreach (var server in new[] { one, other })
                Assert.That(await server.StatusOfAsync("test/needs/AuditReader", cookie), Is.EqualTo(status));
        }
    }

    [Test]
    public async Task An_unknown_name_in_the_database_gives_nothing_and_one_warning()
    {
        var log = new TestLog();
        await using var app = await AccountsTestApp.StartAsync(_database, log: log);
        var cookie = await signInAsync(app, "Librarian StockReader");
        for (var i = 0; i < 2; i++)
            Assert.That(await app.StatusOfAsync("test/needs/StockReader", cookie), Is.EqualTo(HttpStatusCode.OK));
        using var me = await app.SendAsync(HttpMethod.Get, "api/account/me", cookie);
        Assert.That(await me.Content.ReadAsStringAsync(), Does.Contain("\"permissions\":[\"Public\",\"StockReader\"]"));
        Assert.That(log.Text.Split("Warning: Accounts have the permission Librarian,").Length - 1, Is.EqualTo(1));
    }

    [Test]
    public void Claims_from_elsewhere_give_no_permission()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("account-permission", "SuperAdmin"), new Claim(ClaimTypes.Role, "SuperAdmin")], "Other"));
        Assert.That(user.HasPermission(TestPermission.SuperAdmin), Is.False);
    }

    private async Task<string> signInAsync(WebApplication app, string given) =>
        await app.SignInAsync((await _database.AddAccountAsync("ada", given.Split(' ', StringSplitOptions.RemoveEmptyEntries))).Id);
}
