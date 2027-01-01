using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Tests.Administration.Export;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Administration.ApiErrors;

public class ApiErrorPageTests
{
    private const string Page = "api/administration/api-errors";

    private AdministrationDatabase _database = null!;
    private WebApplication _app = null!;
    private string _cookie = null!;

    [SetUp]
    public async Task Start()
    {
        _database = new AdministrationDatabase();
        _app = await AdministrationTestApp.StartAsync(_database);
        _cookie = await _app.SignInWithAsync(_database, "ErrorAuditReader");
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _database.DisposeAsync();
    }

    [TestCase("count=0")]
    [TestCase("count=201")]
    [TestCase("offset=-1")]
    [TestCase("status=bad")]
    [TestCase("accountId=ada")]
    [TestCase("search=a%00b")]
    [TestCase("codes=a%00b")]
    [TestCase("server=a%00b")]
    [TestCase("requestId=a%00b")]
    [TestCase("requestId=01234567890123456789012345678901234567890123456789012345678901234")]
    public async Task Input_that_makes_no_sense_is_refused(string query) =>
        Assert.That(await _app.StatusOfAsync($"{Page}?{query}", _cookie), Is.EqualTo(HttpStatusCode.BadRequest));

    [Test]
    public async Task An_empty_count_is_not_all_errors()
    {
        using var response = await _app.SendAsync(HttpMethod.Get, $"{Page}?count=", _cookie);
        Assert.That((int)(await response.Content.ReadFromJsonAsync<JsonObject>())!["count"]!, Is.EqualTo(50));
    }

    [Test]
    public async Task An_unknown_error_is_not_found() =>
        Assert.That(await _app.StatusOfAsync($"{Page}/{Guid.NewGuid()}", _cookie), Is.EqualTo(HttpStatusCode.NotFound));

    [TestCase("csv")]
    [TestCase("xlsx")]
    public async Task An_export_has_all_columns_and_is_in_the_audit(string format)
    {
        await _database.AddAsync(new ApiError
        {
            At = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc),
            Status = 500,
            Code = "General",
            Message = "=1+1",
            ExceptionType = "System.Exception",
            Method = "GET",
            Path = "/api/books",
            Server = "web-1",
            RequestId = "0HN1"
        });
        using var response = await _app.SendAsync(HttpMethod.Get, $"{Page}/export/{format}?search=books&codes=General&status=500&server=web-1&separator=tab", _cookie);
        var file = await response.Content.ReadAsByteArrayAsync();
        if (format == "xlsx")
            assertExcel(ExcelFile.Read(file));
        else
            Assert.That(Encoding.UTF8.GetString(file), Is.EqualTo("\uFEFF" +
                "\"At (UTC)\"\t\"Status\"\t\"Code\"\t\"Message\"\t\"Exception\"\t\"Method\"\t\"Path\"\t\"User\"\t\"Account id\"\t\"Server\"\t\"Request id\"\r\n" +
                "\"2026-05-01 12:00:00\"\t\"500\"\t\"General\"\t\"'=1+1\"\t\"System.Exception\"\t\"GET\"\t\"/api/books\"\t\"\"\t\"\"\t\"web-1\"\t\"0HN1\"\r\n"));
        Assert.That($"{response.Content.Headers.ContentDisposition}", Does.StartWith("attachment; filename=api-errors-").And.EndsWith($".{format}"));
        await using var db = _database.Open();
        var entry = await db.AuditEntries.SingleAsync(e => e.Kind == "ApiErrorsExported");
        Assert.That(entry.Changes, Is.EqualTo("""[{"field":"Search"},{"field":"Codes","old":null,"new":"General"},{"field":"Status","old":null,"new":500},""" +
            """{"field":"Server","old":null,"new":"web-1"}]"""));
    }

    [TestCase("csv")]
    [TestCase("xlsx")]
    public async Task A_page_of_another_site_cannot_export(string format)
    {
        using var response = await _app.SendAsync(HttpMethod.Get, $"{Page}/export/{format}", _cookie, origin: null, site: "cross-site");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private static void assertExcel(ExcelFile file)
    {
        Assert.That(file.SheetName, Is.EqualTo("API errors"));
        Assert.That(file.Rows, Has.Length.EqualTo(2));
        Assert.That(file.ValuesOf(0), Is.EqualTo(
            new[] { "At (UTC)", "Status", "Code", "Message", "Exception", "Method", "Path", "User", "Account id", "Server", "Request id" }));
        Assert.That(file.ValuesOf(1), Is.EqualTo(new object?[]
        {
            new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc), 500, "General", "=1+1", "System.Exception", "GET", "/api/books", null, null, "web-1", "0HN1"
        }));
        Assert.That(file.HasFormulas, Is.False);
    }
}
