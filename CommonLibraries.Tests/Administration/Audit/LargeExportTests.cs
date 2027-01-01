using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Tests.Administration.LogFiles;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Administration.Audit;

// The memory is that of the whole process, so no other test may run at the same time.
[NonParallelizable]
public class LargeExportTests
{
    private const string Export = "api/administration/audit/export";

    [Test]
    public async Task A_million_rows_need_little_memory_and_one_more_is_refused_for_Excel()
    {
        await using var database = new AdministrationDatabase(inFile: true);
        await using var app = await AdministrationTestApp.StartAsync(database);
        var cookie = await app.SignInWithAsync(database, "AuditReader");
        await using var db = database.Open();
        await db.Database.ExecuteSqlRawAsync("""
            WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000000)
            INSERT INTO AuditEntries (Id, At, Kind, Target, Server, RequestId)
            SELECT printf('019B0000-0000-7000-8000-%012X', i), '2026-05-01 12:00:00', 'OrderPaid', 'Order ' || i, 'web-1', hex(randomblob(10)) FROM n
            """);

        var memoryBefore = GC.GetTotalMemory(forceFullCollection: true);
        long received = 0, most = 0, nextLook = 0;
        using (var response = await app.OpenAsync($"{Export}/xlsx?kinds=OrderPaid", cookie))
        {
            await using var body = await response.Content.ReadAsStreamAsync();
            var buffer = new byte[64 * 1024];
            while (await body.ReadAsync(buffer) is > 0 and var count)
            {
                received += count;
                if (received < nextLook)
                    continue;
                nextLook = received + 5_000_000;
                most = Math.Max(most, GC.GetTotalMemory(forceFullCollection: true) - memoryBefore);
            }
        }
        TestContext.Out.WriteLine($"{received:N0} bytes received, at most {most:N0} bytes more memory");
        Assert.That(received, Is.GreaterThan(20_000_000));
        Assert.That(most, Is.LessThan(5_000_000), "bytes more than before");

        // The export has added its own entry.
        using var refused = await app.SendAsync(HttpMethod.Get, $"{Export}/xlsx?kinds=OrderPaid&kinds=AuditExported", cookie);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(refused.Content.Headers.ContentDisposition, Is.Null);
        var error = (await refused.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.That((string?)error["message"],
            Is.EqualTo("An Excel file has room for 1,000,000 rows, and these are 1,000,001. Choose a shorter time, or export them as CSV."));
        Assert.That(await db.AuditEntries.CountAsync(e => e.Kind == "AuditExported"), Is.EqualTo(1), "what was refused is not an export");
    }
}
