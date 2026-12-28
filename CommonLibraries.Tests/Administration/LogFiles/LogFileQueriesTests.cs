using System.Net;
using System.Net.Http.Json;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Models.LogFiles.DTOs;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>What the page asks the database, on every engine.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
public class LogFileQueriesTests(DatabaseEngine engine)
{
    [OneTimeSetUp]
    public void NeedServer() => EngineDatabase.NeedServer(engine);

    [Test]
    public async Task The_audit_and_the_api_errors_are_asked()
    {
        using var folder = new LogTestFolder();
        await using var database = new AdministrationDatabase(engine);
        var at = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        folder.Add("TestShop-web-1-20260501.log", "2026-05-01 12:00:00.000 ERR [0HN1:3] It failed\n", at);
        await using var app = await folder.StartAppAsync(database, new() { ["Administration:LogFiles:Enabled"] = "false" }, "web-1");
        await database.AddAsync(new ApiError { At = at, Status = 500, Method = "GET", Path = "/", Server = "web-1", RequestId = "0HN1:3" });
        var cookie = await app.SignInWithAsync(database, "LogFilesReader");
        for (var i = 0; i < 2; i++)
            Assert.That(await app.StatusOfAsync("api/administration/log-files/TestShop-web-1-20260501.log", cookie), Is.EqualTo(HttpStatusCode.OK));
        using var response = await app.SendAsync(HttpMethod.Get, "api/administration/log-files/search?requestId=0HN1:3", cookie);
        Assert.That((await response.Content.ReadFromJsonAsync<LogSearchResultDTO>())!.Entries.Single().Text, Is.EqualTo("It failed"));
        await using var db = database.Open();
        Assert.That(await db.AuditEntries.Where(e => e.Kind.StartsWith("LogFile")).OrderBy(e => e.At).Select(e => e.Kind).ToListAsync(),
            Is.EqualTo(["LogFileViewed", "LogFilesSearched"]));
    }
}
