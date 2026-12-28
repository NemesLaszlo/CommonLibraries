using System.Net;
using System.Text;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.Export;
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
    public async Task The_file_has_a_line_for_each_entry()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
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
        using var response = await app.SendAsync(HttpMethod.Get, $"{Export}?separator=semicolon&to=2026-06-01", cookie);
        Assert.That(Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()), Is.EqualTo("\uFEFF" +
            "\"At (UTC)\";\"Kind\";\"Actor\";\"Actor id\";\"Account\";\"Account id\";\"Target\";\"Server\";\"Request id\";\"Changes\"\r\n" +
            $"\"2026-05-01 12:00:00\";\"PriceChanged\";\"'=ada\";\"{ada.Id}\";\"\";\"\";\"Product 7\";\"web-1\";\"0HN1\";" +
            "\"[{\"\"field\"\":\"\"Price\"\",\"\"old\"\":1200,\"\"new\"\":1500}]\"\r\n"));
        Assert.That($"{response.Content.Headers.ContentType}", Is.EqualTo("text/csv; charset=utf-8"));
        Assert.That($"{response.Content.Headers.ContentDisposition}", Does.Match(@"^attachment; filename=audit-\d{4}-\d\d-\d\d-\d{6}\.csv$"));
        Assert.That(await app.StatusOfAsync($"{Export}?separator=space", cookie), Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task An_export_is_in_the_audit_with_its_filters_but_not_with_the_text_of_the_search()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var reader = await _database.AddAccountAsync("reader", "AuditReader");
        var cookie = await app.SignInAsync(reader.Id);
        var account = Guid.NewGuid();
        (await app.SendAsync(HttpMethod.Get, Export, cookie)).Dispose();
        (await app.SendAsync(HttpMethod.Get, $"{Export}?search=zaphod&kinds=OrderPaid&kinds=PriceChanged&accountId={account}&from=2026-05-01T12:00:00%2B02:00", cookie)).Dispose();
        var entries = await entriesAsync();
        Assert.That(entries.Select(e => (e.Kind, e.ActorId)), Is.All.EqualTo(("AuditExported", (Guid?)reader.Id)));
        Assert.That(entries.Select(e => e.Changes), Is.EqualTo([null, """[{"field":"Search"},""" +
            """{"field":"Kinds","old":null,"new":"OrderPaid, PriceChanged"},""" +
            $$"""{"field":"AccountId","old":null,"new":"{{account}}"},""" + """{"field":"From","old":null,"new":"2026-05-01T10:00:00.0000000Z"}]"""]));
    }

    [Test]
    public async Task Many_entries_leave_before_the_last_one_is_read()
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
        using var response = await app.SendAsync(HttpMethod.Get, $"{Export}?kinds=OrderPaid&orderByAsc=true", cookie);
        var lines = (await response.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.That(lines, Has.Length.EqualTo(10_001));
        Assert.That((lines[1].Contains("\"Order 0\""), lines[^1].Contains("\"Order 9999\"")), Is.EqualTo((true, true)));
        Assert.That(sent.WhenRead, Is.GreaterThan(sent.Total * 9 / 10), "of the file was sent when the last row was read");
        Assert.That((await entriesAsync()).Count(e => e.Kind == "AuditExported"), Is.EqualTo(1));
    }

    [Test]
    public async Task Without_its_entry_there_is_no_export()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        await using var db = _database.Open();
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER Full BEFORE INSERT ON AuditEntries BEGIN SELECT RAISE(ABORT, 'full'); END");
        using var response = await app.SendAsync(HttpMethod.Get, Export, cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentDisposition, Is.Null);
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Something went wrong"));
    }

    [Test]
    public async Task A_page_of_another_site_cannot_export()
    {
        await using var app = await AdministrationTestApp.StartAsync(_database);
        var cookie = await app.SignInWithAsync(_database, "AuditReader");
        using var response = await app.SendAsync(HttpMethod.Get, Export, cookie, origin: null, site: "cross-site");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await entriesAsync(), Is.Empty);
    }

    // Without a row, the application can still answer with an error. Later, only the end of the connection tells the caller.
    [TestCase(0, false)]
    [TestCase(5000, true)]
    public async Task A_part_of_a_file_never_looks_like_all_of_it(int rowsBeforeTheFailure, bool expected)
    {
        bool? hasStarted = null;
        await using var app = await AdministrationTestApp.StartAsync(_database, use: app => app.MapGet("/test/export", async (HttpContext context) =>
        {
            try
            {
                await context.Response.WriteCsvAsync("test", DateTimeOffset.UtcNow, CsvSeparator.Comma, ["Number"], failingAfter(rowsBeforeTheFailure), n => [n],
                    context.RequestAborted);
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

    private static async IAsyncEnumerable<int> failingAfter(int rows)
    {
        for (var i = 0; i < rows; i++)
        {
            await Task.Yield();
            yield return i;
        }
        throw new IOException("The database went away.");
    }

    private async Task<AuditEntry[]> entriesAsync()
    {
        await using var db = _database.Open();
        return await db.AuditEntries.Where(e => e.Kind != nameof(AdministrationAuditKind.ApplicationStarted)).OrderBy(e => e.At).ToArrayAsync();
    }
}
