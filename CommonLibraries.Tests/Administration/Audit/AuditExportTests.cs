using System.Net;
using System.Text;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.Export;
using CommonLibraries.Tests.Administration.Export;
using CommonLibraries.Tests.Administration.LogFiles;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Administration.Audit;

public class AuditExportTests
{
    private const string Export = "api/administration/audit/export";

    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AdministrationDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [Test]
    public async Task A_CSV_file_has_a_line_for_each_entry()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        var ada = await addEntryOfAdaAsync();
        using var response = await app.SendAsync(HttpMethod.Get, $"{Export}/csv?separator=semicolon&to=2026-06-01", cookie);
        Assert.That(Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()), Is.EqualTo("\uFEFF" +
            "\"At (UTC)\";\"Kind\";\"Actor\";\"Actor id\";\"Account\";\"Account id\";\"Target\";\"Server\";\"Request id\";\"Changes\"\r\n" +
            $"\"2026-05-01 12:00:00\";\"PriceChanged\";\"'=ada\";\"{ada.Id}\";\"\";\"\";\"Product 7\";\"web-1\";\"0HN1\";" +
            "\"[{\"\"field\"\":\"\"Price\"\",\"\"old\"\":1200,\"\"new\"\":1500}]\"\r\n"));
        Assert.That($"{response.Content.Headers.ContentType}", Is.EqualTo("text/csv; charset=utf-8"));
        Assert.That($"{response.Content.Headers.ContentDisposition}", Does.Match(@"^attachment; filename=audit-\d{4}-\d\d-\d\d-\d{6}\.csv$"));
        Assert.That(await app.StatusOfAsync($"{Export}/csv?separator=space", cookie), Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task An_Excel_file_has_a_row_for_each_entry()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        var ada = await addEntryOfAdaAsync();
        using var response = await app.SendAsync(HttpMethod.Get, $"{Export}/xlsx?to=2026-06-01", cookie);
        var file = ExcelFile.Read(await response.Content.ReadAsByteArrayAsync());
        Assert.That(file.SheetName, Is.EqualTo("Audit"));
        Assert.That(file.Rows, Has.Length.EqualTo(2));
        Assert.That(file.ValuesOf(0),
            Is.EqualTo(new[] { "At (UTC)", "Kind", "Actor", "Actor id", "Account", "Account id", "Target", "Server", "Request id", "Changes" }));
        Assert.That(file.ValuesOf(1), Is.EqualTo(new object?[]
        {
            noon, "PriceChanged", "=ada", $"{ada.Id}", null, null, "Product 7", "web-1", "0HN1", """[{"field":"Price","old":1200,"new":1500}]"""
        }));
        Assert.That(file.HasFormulas, Is.False);
        Assert.That($"{response.Content.Headers.ContentType}", Is.EqualTo("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
        Assert.That($"{response.Content.Headers.ContentDisposition}", Does.Match(@"^attachment; filename=audit-\d{4}-\d\d-\d\d-\d{6}\.xlsx$"));
    }

    [TestCase("csv")]
    [TestCase("xlsx")]
    public async Task An_export_is_in_the_audit_with_its_filters_but_not_with_the_text_of_the_search(string format)
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var reader = await _database.AddAccountAsync("reader", "AuditReader");
        var cookie = await app.SignInAsync(reader.Id);
        var account = Guid.NewGuid();
        (await app.SendAsync(HttpMethod.Get, $"{Export}/{format}", cookie)).Dispose();
        (await app.SendAsync(HttpMethod.Get, $"{Export}/{format}?search=zaphod&kinds=OrderPaid&kinds=PriceChanged&accountId={account}&from=2026-05-01T12:00:00%2B02:00", cookie)).Dispose();
        var entries = await entriesAsync();
        Assert.That(entries.Select(e => (e.Kind, e.ActorId)), Is.All.EqualTo(("AuditExported", (Guid?)reader.Id)));
        Assert.That(entries.Select(e => e.Changes), Is.EqualTo([null, """[{"field":"Search"},""" +
            """{"field":"Kinds","old":null,"new":"OrderPaid, PriceChanged"},""" +
            $$"""{"field":"AccountId","old":null,"new":"{{account}}"},""" + """{"field":"From","old":null,"new":"2026-05-01T10:00:00.0000000Z"}]"""]));
    }

    [TestCase("csv")]
    [TestCase("xlsx")]
    public async Task Many_entries_leave_before_the_last_one_is_read(string format)
    {
        var sent = new SentBytes();
        await using var app = await AdministrationTestApp.StartAsync(_database, builder: b =>
        {
            b.Services.AddSingleton(sent);
            b.Services.ConfigureDbContext<AdministrationTestDbContext>(options => options.AddInterceptors(sent));
        }, use: app => app.Use(sent.CountAsync));
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        await _database.AddAsync([.. Enumerable.Range(0, 10_000).Select(i => new AuditEntry
        {
            At = noon.AddSeconds(i),
            Kind = "OrderPaid",
            Target = $"Order {i}",
            Server = "web-1"
        })]);
        using var response = await app.SendAsync(HttpMethod.Get, $"{Export}/{format}?kinds=OrderPaid&orderByAsc=true", cookie);
        var file = await response.Content.ReadAsByteArrayAsync();
        var targets = format == "xlsx"
            ? ExcelFile.Read(file).Rows.Select(r => $"{r[6].Value}")
            : Encoding.UTF8.GetString(file).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split("\",\"")[6]);
        Assert.That(targets.Skip(1), Is.EqualTo(Enumerable.Range(0, 10_000).Select(i => $"Order {i}")));
        Assert.That(sent.WhenRead, Is.GreaterThan(sent.Total * 9 / 10), "of the file was sent when the last row was read");
        Assert.That((await entriesAsync()).Count(e => e.Kind == "AuditExported"), Is.EqualTo(1));
    }

    [TestCase("csv")]
    [TestCase("xlsx")]
    public async Task Without_its_entry_there_is_no_export(string format)
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        await using var db = _database.Open();
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER Full BEFORE INSERT ON AuditEntries BEGIN SELECT RAISE(ABORT, 'full'); END");
        using var response = await app.SendAsync(HttpMethod.Get, $"{Export}/{format}", cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentDisposition, Is.Null);
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Something went wrong"));
    }

    [TestCase("csv")]
    [TestCase("xlsx")]
    public async Task A_page_of_another_site_cannot_export(string format)
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        using var response = await app.SendAsync(HttpMethod.Get, $"{Export}/{format}", cookie, origin: null, site: "cross-site");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await entriesAsync(), Is.Empty);
    }

    [TestCase("csv")]
    [TestCase("xlsx")]
    public async Task Nothing_goes_on_after_the_caller_has_left(string format)
    {
        var sent = new SentBytes();
        var log = new TestLog();
        var ended = new TaskCompletionSource();
        await using var app = await AdministrationTestApp.StartAsync(_database, log: log, use: app =>
        {
            app.Use(async (HttpContext context, RequestDelegate next) =>
            {
                try
                {
                    await next(context);
                }
                finally
                {
                    if (context.Request.Path.StartsWithSegments($"/{Export}"))
                        ended.SetResult();
                }
            });
            app.Use(sent.CountAsync);
        });
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        await _database.AddAsync([.. Enumerable.Range(0, 50_000).Select(_ => new AuditEntry { At = noon, Kind = "OrderPaid", Target = $"{Guid.NewGuid()}" })]);
        using (var response = await app.OpenAsync($"{Export}/{format}", cookie))
        await using (var body = await response.Content.ReadAsStreamAsync())
            await body.ReadExactlyAsync(new byte[20_000]);
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(sent.Total, Is.LessThan(500_000), "bytes of about 2 MB (Excel) or 5 MB (CSV)");
        Assert.That(log.Text, Does.Not.Contain("Error: ").And.Not.Contain("Synchronous"));
        await using var db = _database.Open();
        Assert.That(await db.ApiErrors.CountAsync(), Is.Zero);
    }

    // Without a row, the application can still answer with an error. Later, only the end of the connection tells the caller.
    [TestCase("csv", 0, false)]
    [TestCase("csv", 5000, true)]
    [TestCase("xlsx", 0, false)]
    [TestCase("xlsx", 5000, true)]
    public async Task A_part_of_a_file_never_looks_like_all_of_it(string format, int rowsBeforeTheFailure, bool expected)
    {
        bool? hasStarted = null;
        await using var app = await AdministrationTestApp.StartAsync(_database, use: app => app.MapGet("/test/export", async (HttpContext context) =>
        {
            try
            {
                ExportColumn<Guid>[] columns = [new("Id", 38, id => id)];
                var rows = failingAfter(rowsBeforeTheFailure);
                await (format == "xlsx"
                    ? context.Response.WriteExcelAsync("test", "Test", DateTimeOffset.UtcNow, columns, rows, context.RequestAborted)
                    : context.Response.WriteCsvAsync("test", DateTimeOffset.UtcNow, CsvSeparator.Comma, columns, rows, context.RequestAborted));
            }
            finally
            {
                hasStarted = context.Response.HasStarted;
            }
        }));
        using var client = app.GetTestClient();
        Assert.That(async () => await client.GetStringAsync("test/export"), Throws.Exception);
        Assert.That(hasStarted, Is.EqualTo(expected));
    }

    private static async IAsyncEnumerable<Guid> failingAfter(int rows)
    {
        for (var i = 0; i < rows; i++)
        {
            await Task.Yield();
            yield return Guid.NewGuid();
        }
        throw new IOException("The database went away.");
    }

    private async Task<Account> addEntryOfAdaAsync()
    {
        var ada = await _database.AddAccountAsync("=ada");
        await _database.AddAsync(new AuditEntry
        {
            At = noon,
            Kind = "PriceChanged",
            ActorId = ada.Id,
            Target = "Product 7",
            Server = "web-1",
            RequestId = "0HN1",
            Changes = """[{"field":"Price","old":1200,"new":1500}]"""
        });
        return ada;
    }

    private async Task<AuditEntry[]> entriesAsync()
    {
        await using var db = _database.Open();
        return await db.AuditEntries.Where(e => e.Kind != nameof(AdministrationAuditKind.ApplicationStarted)).OrderBy(e => e.At).ToArrayAsync();
    }
}
