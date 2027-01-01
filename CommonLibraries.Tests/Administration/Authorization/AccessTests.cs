using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Controllers;
using CommonLibraries.AspNetCore.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommonLibraries.Tests.Administration.Authorization;

/// <summary>Who may open which page of the administration.</summary>
public partial class AccessTests
{
    private const string Everybody = "everybody";

    /// <summary>Every endpoint of the library with the permission it needs. A new endpoint fails the test until it is here.</summary>
    private static readonly Dictionary<string, string> endpoints = new()
    {
        ["GET api/administration/audit"] = "AuditReader",
        ["GET api/administration/audit/{id:guid}"] = "AuditReader",
        ["GET api/administration/audit/kinds"] = "AuditReader",
        ["GET api/administration/audit/export/csv"] = "AuditReader",
        ["GET api/administration/audit/export/xlsx"] = "AuditReader",
        ["GET api/administration/api-errors"] = "ErrorAuditReader",
        ["GET api/administration/api-errors/{id:guid}"] = "ErrorAuditReader",
        ["GET api/administration/api-errors/export/csv"] = "ErrorAuditReader",
        ["GET api/administration/api-errors/export/xlsx"] = "ErrorAuditReader",
        ["GET api/administration/log-files"] = "LogFilesReader",
        ["GET api/administration/log-files/{name}"] = "LogFilesReader",
        ["GET api/administration/log-files/search"] = "LogFilesReader",
        ["GET api/administration/log-files/download"] = "LogFilesReader",
        ["GET api/administration/app-config"] = "SuperAdmin",
        ["PUT api/administration/app-config"] = "SuperAdmin",
        ["PUT api/administration/app-config/logo"] = "SuperAdmin",
        ["DELETE api/administration/app-config/logo"] = "SuperAdmin",
        ["GET api/administration/logo/{key}"] = Everybody,
        ["GET api/administration/status"] = "StatusReader",
        ["GET test/pages/audit"] = "AuditReader",
        ["POST test/pages/audit"] = "AuditReader",
        ["GET test/pages/audit/download"] = "AuditReader",
        ["GET test/pages/audit/{id:guid}"] = "AuditReader",
        ["GET test/pages/errors"] = "ErrorAuditReader",
        ["GET test/pages/log-files"] = "LogFilesReader",
        ["GET test/pages/status"] = "StatusReader",
        ["GET test/pages/app-config"] = "SuperAdmin"
    };

    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AdministrationDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    private Task<WebApplication> startAsync(Dictionary<string, string?>? settings = null) =>
        AdministrationTestApp.StartAsync(_database, settings, builder: b =>
        {
            TestPages.Add(b);
            b.Services.Common().AddCors(rules => rules.SetDefault(b.Configuration));
        });

    [Test]
    public async Task Every_endpoint_needs_its_permission()
    {
        await using var app = await startAsync();
        var found = endpointsOf(app).ToArray();
        Assert.That(found.ToDictionary(nameOf, permissionOf), Is.EquivalentTo(endpoints));
        Assert.Multiple(() =>
        {
            foreach (var endpoint in found.Where(e => permissionOf(e) != Everybody))
            {
                Assert.That(endpoint.Metadata.GetMetadata<AllowIncompleteProfileAttribute>(), Is.Not.Null, $"{nameOf(endpoint)} without a profile");
                Assert.That(endpoint.Metadata.OfType<IAuthorizeData>().Any(a => a.AuthenticationSchemes == SignedInUser.Scheme), Is.True,
                    $"{nameOf(endpoint)} with the login of the accounts");
            }
        });
    }

    [Test]
    public async Task A_permission_opens_its_pages_and_nothing_else()
    {
        await using var app = await startAsync();
        string[] all = [.. AdministrationPermissions.All, nameof(AdministrationTestPermission.Moderator)];
        foreach (var held in all)
        {
            var cookie = await app.SignInWithAsync(_database, held);
            foreach (var (endpoint, needed) in endpoints)
                Assert.That(await opensAsync(app, endpoint, cookie), Is.EqualTo(needed == Everybody || held == needed || held == "SuperAdmin"),
                    $"{endpoint} with {held}");
        }
    }

    [Test]
    public async Task A_permission_of_the_application_opens_the_pages_it_includes()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInWithAsync(_database, nameof(AdministrationTestPermission.ShopManager));
        foreach (var (endpoint, needed) in endpoints)
            Assert.That(await opensAsync(app, endpoint, cookie), Is.EqualTo(needed is Everybody or "AuditReader" or "StatusReader"), endpoint);
    }

    [Test]
    public async Task Without_a_permission_nothing_opens()
    {
        await using var app = await startAsync();
        var member = await app.SignInWithAsync(_database);
        Assert.Multiple(async () =>
        {
            foreach (var (endpoint, needed) in endpoints.Where(e => e.Value != Everybody))
            {
                Assert.That(await statusOfAsync(app, endpoint, null), Is.EqualTo(HttpStatusCode.Unauthorized), $"{endpoint} for a visitor");
                Assert.That(await statusOfAsync(app, endpoint, member), Is.EqualTo(HttpStatusCode.Forbidden), $"{endpoint} for a member");
            }
        });
    }

    [Test]
    public async Task A_permission_that_was_taken_away_opens_nothing_any_more()
    {
        await using var app = await startAsync(new() { ["LoginSettings:SessionCheckInterval"] = "00:00:01" });
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        Assert.That(await app.StatusOfAsync("test/pages/audit", cookie), Is.EqualTo(HttpStatusCode.OK));
        await using var db = _database.Open();
        await db.AccountPermissions.ExecuteDeleteAsync();
        var status = HttpStatusCode.OK;
        for (var i = 0; i < 100 && status == HttpStatusCode.OK; i++)
        {
            await Task.Delay(100);
            status = await app.StatusOfAsync("test/pages/audit", cookie);
        }
        Assert.That(status, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task No_browser_or_proxy_keeps_an_answer()
    {
        await using var app = await startAsync();
        using var response = await app.SendAsync(HttpMethod.Get, "test/pages/audit", await app.SignInWithAsync(_database, "AuditReader"));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
    }

    [Test]
    public async Task Errors_have_the_codes_of_the_application()
    {
        await using var app = await startAsync();
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        using var missing = await app.SendAsync(HttpMethod.Get, $"test/pages/audit/{Guid.Empty}", cookie);
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await missing.Content.ReadAsStringAsync(), Does.Contain("NotFound").And.Contain("There is no such entry"));
        using var wrong = await app.PostAsync("test/pages/audit", new { text = "too long" }, cookie);
        Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await wrong.Content.ReadAsStringAsync(), Does.Contain("InvalidInput"));
        using var right = await app.PostAsync("test/pages/audit", new { text = "short" }, cookie);
        Assert.That(await right.Content.ReadFromJsonAsync<string>(), Is.EqualTo("short"));
    }

    [Test]
    public async Task Input_is_checked_also_when_the_filters_of_the_application_do_not()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database, builder: b =>
        {
            TestPages.Add(b);
            b.Services.Replace(ServiceDescriptor.Singleton(new RequestFilterSettings()));
        });
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        using var wrong = await app.PostAsync("test/pages/audit", new { text = "too long" }, cookie);
        Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await wrong.Content.ReadAsStringAsync(), Does.Contain("The input is not valid"));
    }

    // A GET that writes into the audit. The other pages only read, and the browser does not show their answers to another site.
    [TestCase("same-origin", null, HttpStatusCode.OK)]
    [TestCase("none", null, HttpStatusCode.OK)]
    [TestCase(null, null, HttpStatusCode.OK)]
    [TestCase("same-site", null, HttpStatusCode.Forbidden)]
    [TestCase("cross-site", null, HttpStatusCode.Forbidden)]
    [TestCase("same-site", "https://app.example.com", HttpStatusCode.OK)]
    [TestCase("cross-site", "https://app.example.com", HttpStatusCode.OK)]
    [TestCase("same-site", "https://other.example.com", HttpStatusCode.Forbidden)]
    [TestCase("something-new", null, HttpStatusCode.Forbidden)]
    [TestCase(null, "https://other.example.com", HttpStatusCode.Forbidden)]
    [TestCase(null, "http://localhost", HttpStatusCode.OK)]
    public async Task A_page_of_another_site_cannot_start_a_download(string? site, string? origin, HttpStatusCode expected)
    {
        await using var app = await startAsync(new()
        {
            ["HttpSettings:Cors:AllowOrigins:0"] = "https://app.example.com",
            ["HttpSettings:Cors:AllowCredentials"] = "true"
        });
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        using var response = await app.SendAsync(HttpMethod.Get, "test/pages/audit/download", cookie, origin, site);
        Assert.That(response.StatusCode, Is.EqualTo(expected));
        Assert.That(await app.StatusOfAsync("test/pages/audit", cookie), Is.EqualTo(HttpStatusCode.OK));
    }

    private static IEnumerable<RouteEndpoint> endpointsOf(WebApplication app) => app.Services.GetRequiredService<EndpointDataSource>().Endpoints
        .OfType<RouteEndpoint>().Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo is { } type &&
            (type.Assembly == typeof(AdministrationController).Assembly || type.IsSubclassOf(typeof(AdministrationController))));

    private static string nameOf(RouteEndpoint endpoint) =>
        $"{endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single()} {endpoint.RoutePattern.RawText}";

    private static string permissionOf(RouteEndpoint endpoint) => endpoint.Metadata.GetMetadata<IAllowAnonymous>() != null
        ? Everybody
        : string.Join(" and ", endpoint.Metadata.OfType<IAuthorizeData>().Select(a => a.Policy).Where(p => p != null).DefaultIfEmpty("only a login"));

    private static async Task<bool> opensAsync(WebApplication app, string endpoint, string cookie) =>
        await statusOfAsync(app, endpoint, cookie) is not (HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized);

    private static async Task<HttpStatusCode> statusOfAsync(WebApplication app, string endpoint, string? cookie)
    {
        var parts = endpoint.Split(' ');
        using var response = await app.SendAsync(new HttpMethod(parts[0]), routeValue().Replace(parts[1], Guid.Empty.ToString()), cookie, site: "same-origin");
        return response.StatusCode;
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex routeValue();
}
