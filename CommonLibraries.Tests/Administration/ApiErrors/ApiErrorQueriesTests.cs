using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Tests.Administration.Export;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace CommonLibraries.Tests.Administration.ApiErrors;

/// <summary>List, search, filters and details on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class ApiErrorQueriesTests(DatabaseEngine engine)
{
    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private AdministrationDatabase _database = null!;
    private WebApplication _app = null!;
    private string _cookie = null!;
    private Account _ada = null!;
    private Guid _gone;
    private Dictionary<string, ApiError> _errors = null!;

    [OneTimeSetUp]
    public async Task Start()
    {
        EngineDatabase.NeedServer(engine);
        _database = new AdministrationDatabase(engine);
        _app = await AdministrationTestApp.StartAsync(_database);
        _cookie = await _app.SignInWithAsync(_database, "ErrorAuditReader");
        _ada = await _database.AddAccountAsync("Ada.Lovelace");
        var agnes = await _database.AddAccountAsync("\u00c1gnes_1");
        _gone = Guid.NewGuid();
        _errors = new()
        {
            ["missing"] = error(0, 404, "NotFound", "/api/books/7", _ada.Id),
            ["input"] = error(1, 400, "InvalidInput", "/api/Orders", agnes.Id, "web-2"),
            ["crash"] = error(2, 500, null, "/api/orders/100%/pay", request: "0HN7:00000002"),
            ["first"] = error(3, 404, "NotFound", "/api/caf\u00e9", _gone),
            ["second"] = error(3, 409, "General", "/api/books_old", _ada.Id)
        };
        await _database.AddAsync([.. _errors.Values]);
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_app != null)
            await _app.DisposeAsync();
        if (_database != null)
            await _database.DisposeAsync();
    }

    [TestCase("search=lovelace", "second missing")]
    [TestCase("search=%C3%81gnes", "input")]
    [TestCase("search=ORDERS", "crash input")]
    [TestCase("search=caf%C3%A9", "first")]
    [TestCase("search=%25", "crash")]
    [TestCase("search=_", "second input")]
    [TestCase("search=no-such-page", "")]
    [TestCase("codes=NotFound", "first missing")]
    [TestCase("codes=NotFound&codes=General", "second first missing")]
    [TestCase("codes=", "second first crash input missing")]
    [TestCase("status=404", "first missing")]
    [TestCase("status=404&search=books", "missing")]
    [TestCase("server=web-2", "input")]
    [TestCase("requestId=0HN7:00000002", "crash")]
    [TestCase("requestId=0HN7", "")]
    [TestCase("from=2026-05-01T15:00:00%2B02:00&to=2026-05-01T14:30:00Z", "crash input")]
    [TestCase("from=2026-05-01T15:00:00", "second first")]
    public async Task Filters_find_their_errors(string filter, string expected)
    {
        var names = expected.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var query = $"{filter}{(filter.Contains("to=") ? "" : "&to=2026-06-01")}";
        var page = await readAsync($"?{query}");
        Assert.That(page["items"]!.AsArray().Select(nameOf), Is.EquivalentTo(names));
        Assert.That((int)page["totalItemCount"]!, Is.EqualTo(names.Length));
        await _app.AssertExportsAsync("api/administration/api-errors/export", query, _cookie, names.Length);
    }

    [Test]
    public async Task An_account_has_its_errors()
    {
        Assert.That((await readAsync($"?accountId={_ada.Id}"))["items"]!.AsArray().Select(nameOf), Is.EquivalentTo(["second", "missing"]));
        Assert.That((await readAsync($"?accountId={_gone}"))["items"]!.AsArray().Select(nameOf), Is.EqualTo(["first"]));
    }

    [Test]
    public async Task Pages_have_every_error_once()
    {
        var found = new List<string>();
        for (var offset = 0; offset < 6; offset += 2)
            found.AddRange((await readAsync($"?to=2026-06-01&count=2&offset={offset}"))["items"]!.AsArray().Select(nameOf));
        Assert.That(found, Is.Unique.And.Count.EqualTo(5));
        Assert.That(found[2..], Is.EqualTo(["crash", "input", "missing"]), "the newest first");
        Assert.That((await readAsync("?to=2026-06-01&count=3&orderByAsc=true"))["items"]!.AsArray().Select(nameOf), Is.EqualTo(["missing", "input", "crash"]));
    }

    [Test]
    public async Task The_list_is_short_and_the_details_have_everything()
    {
        var item = (await readAsync("?server=web-1&codes=NotFound&search=books"))["items"]!.AsArray().Single()!.AsObject();
        var expected = new JsonObject
        {
            ["id"] = _errors["missing"].Id,
            ["at"] = "2026-05-01T12:00:00Z",
            ["status"] = 404,
            ["code"] = "NotFound",
            ["method"] = "GET",
            ["path"] = "/api/books/7",
            ["accountId"] = _ada.Id,
            ["userName"] = "Ada.Lovelace"
        };
        Assert.That(JsonNode.DeepEquals(item, expected), Is.True, item.ToJsonString());
        var error = await readAsync($"/{_errors["missing"].Id}");
        (expected["message"], expected["exceptionType"], expected["server"], expected["requestId"]) = ("Fixed text", "System.Exception", "web-1", "0HN1");
        Assert.That(JsonNode.DeepEquals(error, expected), Is.True, error.ToJsonString());
        Assert.That((string?)(await readAsync($"/{_errors["first"].Id}"))["userName"], Is.Null, "an account that was deleted");
    }

    [Test]
    public async Task An_error_that_happens_is_stored()
    {
        (await _app.SendAsync(HttpMethod.Get, "test/failing/long-name", await _app.SignInAsync(_ada.Id))).Dispose();
        var error = (await _app.StoredErrorsAsync(_database)).Single(e => e.Path == "/test/failing/long-name");
        Assert.That((error.Status, error.AccountId, error.ExceptionType!.Length), Is.EqualTo((500, (Guid?)_ada.Id, 200)));
        Assert.That(error.At, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(1)));
    }

    private static ApiError error(int hours, int status, string? code, string path, Guid? account = null, string server = "web-1", string request = "0HN1") => new()
    {
        At = noon.AddHours(hours),
        Status = status,
        Code = code,
        Message = "Fixed text",
        ExceptionType = "System.Exception",
        Method = "GET",
        Path = path,
        AccountId = account,
        Server = server,
        RequestId = request
    };

    private async Task<JsonObject> readAsync(string path)
    {
        using var response = await _app.SendAsync(HttpMethod.Get, $"api/administration/api-errors{path}", _cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private string nameOf(JsonNode? item) => _errors.Single(e => e.Value.Id == (Guid)item!["id"]!).Key;
}
