using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace CommonLibraries.Tests.Administration.Audit;

public class AuditPageTests
{
    private enum ShopKind
    {
        ProductChanged,
        OrderPaid
    }

    private AdministrationDatabase _database = null!;
    private WebApplication _app = null!;
    private string _cookie = null!;

    [SetUp]
    public async Task Start()
    {
        _database = new AdministrationDatabase();
        _app = await AdministrationTestApp.StartAsync(_database, administration: a => a.AddAuditKinds<ShopKind>());
        _cookie = await _app.SignInWithAsync(_database, "AuditReader");
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Test]
    public async Task The_kinds_are_those_of_the_library_and_of_the_application()
    {
        using var response = await _app.SendAsync(HttpMethod.Get, "api/administration/audit/kinds", _cookie);
        var kinds = (await response.Content.ReadFromJsonAsync<string[]>())!;
        Assert.That(kinds[0], Is.EqualTo("ApplicationStarted"));
        Assert.That(kinds[^2..], Is.EqualTo(["ProductChanged", "OrderPaid"]));
    }

    [TestCase("count=0")]
    [TestCase("count=201")]
    [TestCase("count=many")]
    [TestCase("offset=-1")]
    [TestCase("from=yesterday")]
    [TestCase("to=2026-05-01T12:00:00+02:00", Description = "a plus sign in an address is a space")]
    [TestCase("actorId=ada")]
    [TestCase("search=a%00b")]
    [TestCase("kinds=OrderPaid&kinds=a%00b")]
    public async Task Input_that_makes_no_sense_is_refused(string query)
    {
        using var response = await _app.SendAsync(HttpMethod.Get, $"api/administration/audit?{query}", _cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("InvalidInput"));
    }

    [Test]
    public async Task A_long_search_is_refused()
    {
        Assert.That(await _app.StatusOfAsync($"api/administration/audit?search={new string('a', 256)}", _cookie), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await _app.StatusOfAsync($"api/administration/audit?search={new string('a', 257)}", _cookie), Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task An_empty_count_is_not_all_entries()
    {
        using var response = await _app.SendAsync(HttpMethod.Get, "api/administration/audit?count=&offset=", _cookie);
        Assert.That((int)(await response.Content.ReadFromJsonAsync<JsonObject>())!["count"]!, Is.EqualTo(50));
    }

    [Test]
    public async Task An_unknown_entry_is_not_found()
    {
        using var response = await _app.SendAsync(HttpMethod.Get, $"api/administration/audit/{Guid.NewGuid()}", _cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("NotFound").And.Contain("There is no such entry"));
    }
}
