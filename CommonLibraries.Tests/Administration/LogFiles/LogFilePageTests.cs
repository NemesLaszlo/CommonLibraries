using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Tests.Administration.LogFiles;

public class LogFilePageTests
{
    private const string Page = "api/administration/log-files";

    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private LogTestFolder _folder = null!;
    private AdministrationDatabase _database = null!;
    private TestClock _clock = null!;

    [SetUp]
    public void Start()
    {
        _folder = new LogTestFolder();
        _database = new AdministrationDatabase();
        _clock = new TestClock();
    }

    [TearDown]
    public async Task Stop()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    private async Task<(WebApplication App, string Cookie)> startAsync(string server = "web-1", bool writes = false, string? folder = null)
    {
        var app = await _folder.StartAppAsync(_database, new()
        {
            ["Administration:LogFiles:Enabled"] = $"{writes}",
            ["Administration:LogFiles:Folder"] = folder
        }, server, b => b.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_clock)));
        return (app, await app.SignInWithAsync(_database, "LogFilesReader"));
    }

    [Test]
    public async Task The_list_has_names_and_no_folder()
    {
        _folder.Add("TestShop-web-1-20260501.log", "12345", noon);
        _folder.Add("TestShop-web-2-20260501_001.log", "123", noon.AddHours(1));
        _folder.Add("OtherShop-web-1-20260501.log", "another application");
        _folder.Add("TestShop-web-1-20260501.log.bak", "a copy");
        _folder.Add("TestShop-web-1.log", "no day");
        Directory.CreateDirectory(Path.Combine(_folder.Path, "TestShop-web-3-20260501.log"));
        var (app, cookie) = await startAsync();
        await using var _ = app;
        var list = await jsonAsync(app, Page, cookie);
        Assert.That(list["items"]!.ToJsonString(), Is.EqualTo(
            """[{"name":"TestShop-web-2-20260501_001.log","server":"web-2","size":3,"modified":"2026-05-01T13:00:00Z"},""" +
            """{"name":"TestShop-web-1-20260501.log","server":"web-1","size":5,"modified":"2026-05-01T12:00:00Z"}]"""));
        list.AsObject().Remove("items");
        Assert.That(list.ToJsonString(), Is.EqualTo(
            """{"answeredBy":"web-1","enabled":false,"reason":"SwitchedOff","offset":0,"count":50,"totalItemCount":2}"""));
        Assert.That(await entriesAsync(), Is.Empty);
    }

    [TestCase("offset=1&count=1", "03")]
    [TestCase("count=2", "04 03")]
    [TestCase("server=web-2", "04")]
    [TestCase("server=web%202", "")]
    [TestCase("from=2026-05-03T00:00:00Z", "04 03")]
    [TestCase("from=2026-05-02T12:00:00Z", "04 03 02")]
    // The file of the third day was last written after this moment, but starts before it.
    [TestCase("to=2026-05-03T12:00:00%2B02:00", "03 02 01")]
    [TestCase("to=2026-05-03T01:00:00Z", "02 01")]
    [TestCase("from=2026-05-02T18:00:00Z&to=2026-05-02T20:00:00Z", "")]
    public async Task Filters_find_the_files_with_lines_of_that_time(string filter, string expected)
    {
        foreach (var day in new[] { 1, 2, 3 })
            _folder.Add($"TestShop-web-1-2026050{day}.log", $"2026-05-0{day} 09:00:00.000 INF [] text\n", noon.AddDays(day - 1));
        _folder.Add("TestShop-web-2-20260504.log", "2026-05-04 09:00:00.000 INF [] text\n", noon.AddDays(3));
        var (app, cookie) = await startAsync();
        await using var _ = app;
        var items = (await jsonAsync(app, $"{Page}?{filter}", cookie))["items"]!.AsArray();
        Assert.That(string.Join(' ', items.Select(i => ((string)i!["name"]!)[^6..^4])), Is.EqualTo(expected));
    }

    [Test]
    public async Task Two_servers_with_one_folder_both_show_all_files_and_name_themselves()
    {
        var (first, firstCookie) = await startAsync("web-1", writes: true);
        await using var _ = first;
        var (second, secondCookie) = await startAsync("web-2", writes: true);
        await using var __ = second;
        foreach (var (app, cookie, name) in new[] { (first, firstCookie, "web-1"), (second, secondCookie, "web-2") })
        {
            var list = await jsonAsync(app, Page, cookie);
            Assert.That(((string)list["answeredBy"]!, (bool)list["enabled"]!, (string?)list["reason"]), Is.EqualTo((name, true, (string?)null)));
            Assert.That(list["items"]!.AsArray().Select(i => (string)i!["server"]!), Is.EquivalentTo(new[] { "web-1", "web-2" }));
        }
    }

    [Test]
    public async Task A_file_of_another_server_that_is_not_here_names_both()
    {
        var (app, cookie) = await startAsync("web 1");
        await using var _ = app;
        using var response = await app.SendAsync(HttpMethod.Get, $"{Page}/TestShop-web-2-20260501.log", cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var error = (await response.Content.ReadFromJsonAsync<JsonNode>())!;
        Assert.That((string)error["error"]!, Is.EqualTo("NotFound"));
        Assert.That(error["details"]!.ToJsonString(), Is.EqualTo("""{"answeredBy":"web 1","server":"web-2"}"""));
    }

    // Beside the folder there is a file that a way out of it would find.
    [TestCase("..%2Fsecret.txt")]
    [TestCase("..%5Csecret.txt")]
    [TestCase("..%2FTestShop-web-1-20260501.log")]
    [TestCase("logs%2FTestShop-web-1-20260502.log")]
    [TestCase(".%2FTestShop-web-1-20260502.log")]
    [TestCase("TestShop-web-1-20260502.log%2F..%2F..%2Fsecret.txt")]
    [TestCase("%2Fetc%2Fpasswd")]
    [TestCase("C:%5CWindows%5Cwin.ini")]
    [TestCase("%5C%5Clocalhost%5CC$%5CWindows%5Cwin.ini")]
    [TestCase("TestShop-web-1-20260502.log::$DATA")]
    [TestCase("TestShop-web-1-20260502.log:hidden")]
    [TestCase("TestShop-web-1-20260502.log.")]
    [TestCase("TestShop-web-1-20260502.log%20")]
    [TestCase("TESTSHOP-web-1-20260502.log")]
    [TestCase("TESTSH~1.LOG")]
    [TestCase("CON")]
    [TestCase("NUL.log")]
    [TestCase("notes.txt")]
    [TestCase("*")]
    [TestCase("TestShop-web-1-2026050?.log")]
    [TestCase("TestShop-web-1-20260509.log")]
    public async Task Only_a_name_of_the_list_is_opened(string name)
    {
        _folder.Add("secret.txt", "secret");
        _folder.Add("TestShop-web-1-20260501.log", "secret");
        var logs = Directory.CreateDirectory(Path.Combine(_folder.Path, "logs")).FullName;
        await File.WriteAllTextAsync(Path.Combine(logs, "TestShop-web-1-20260502.log"), "secret");
        await File.WriteAllTextAsync(Path.Combine(logs, "notes.txt"), "secret");
        var (app, cookie) = await startAsync(folder: logs);
        await using var _ = app;
        Assert.That(await app.StatusOfAsync($"{Page}/TestShop-web-1-20260502.log", cookie), Is.EqualTo(HttpStatusCode.OK));
        foreach (var path in new[] { $"{Page}/{name.Replace("?", "%3F", StringComparison.Ordinal)}", $"{Page}/download?names={name.Replace("?", "%3F", StringComparison.Ordinal)}" })
        {
            using var response = await app.SendAsync(HttpMethod.Get, path, cookie);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound).Or.EqualTo(HttpStatusCode.BadRequest), path);
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("secret").And.Not.Contain(_folder.Path));
        }
        Assert.That((await entriesAsync()).Select(e => e.Target), Is.EqualTo(["TestShop-web-1-20260502.log"]));
    }

    [Test]
    public async Task A_link_is_no_log_file()
    {
        var target = _folder.Add("secret.txt", "secret");
        var logs = Directory.CreateDirectory(Path.Combine(_folder.Path, "logs")).FullName;
        try
        {
            File.CreateSymbolicLink(Path.Combine(logs, "TestShop-web-1-20260501.log"), target);
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows lets only administrators and developers make links. Linux has none of this.");
        }
        var (app, cookie) = await startAsync(folder: logs);
        await using var _ = app;
        Assert.That((int)(await jsonAsync(app, Page, cookie))["totalItemCount"]!, Is.Zero);
        Assert.That(await app.StatusOfAsync($"{Page}/TestShop-web-1-20260501.log", cookie), Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task The_file_of_today_is_read_while_it_is_written()
    {
        var (app, cookie) = await startAsync(writes: true);
        await using var _ = app;
        var name = _folder.Names.Single();
        for (var i = 0; i < 3; i++)
        {
            app.Logger.LogInformation("Order {Order} is paid", i);
            var part = await jsonAsync(app, $"{Page}/{name}", cookie);
            Assert.That((string)part["text"]!, Does.Contain($"INF [] Order {i} is paid\n"));
            var listed = (await jsonAsync(app, Page, cookie))["items"]![0]!;
            // Every request adds lines of its own.
            Assert.That((long)listed["size"]!, Is.GreaterThanOrEqualTo((long)part["size"]!).And.LessThanOrEqualTo(_folder.Text.Length));
            Assert.That((DateTime)listed["modified"]!, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(1)));
        }
    }

    [Test]
    public async Task An_open_reader_keeps_nobody_from_deleting_a_file()
    {
        _folder.Add("TestShop-web-1-20260501.log", new string('x', 30_000_000));
        var (app, cookie) = await startAsync();
        await using var _ = app;
        using var response = await app.OpenAsync($"{Page}/download?names=TestShop-web-1-20260501.log", cookie);
        await using var body = await response.Content.ReadAsStreamAsync();
        Assert.That(await body.ReadAsync(new byte[10]), Is.Positive);
        File.Delete(Path.Combine(_folder.Path, "TestShop-web-1-20260501.log"));
        Assert.That(_folder.Names, Is.Empty);
        await body.CopyToAsync(Stream.Null);
    }

    [Test]
    public async Task Ten_parts_of_a_file_are_one_entry_for_each_reader_and_hour()
    {
        _folder.Add("TestShop-web-1-20260501.log", string.Concat(Enumerable.Range(0, 300_000).Select(i => $"line {i} with words\n")));
        _folder.Add("TestShop-web-1-20260502.log", "one\n");
        var (app, cookie) = await startAsync();
        await using var _ = app;
        long before = 0;
        for (var i = 0; i < 10; i++)
        {
            var part = await jsonAsync(app, $"{Page}/TestShop-web-1-20260501.log{(i == 0 ? "" : $"?before={before}")}", cookie);
            before = (long)part["start"]!;
            Assert.That(before, Is.Positive);
        }
        Assert.That((await entriesAsync()).Select(e => (e.Kind, e.Target)), Is.EqualTo(new[] { ("LogFileViewed", "TestShop-web-1-20260501.log") }));
        await jsonAsync(app, $"{Page}/TestShop-web-1-20260502.log", cookie);
        await jsonAsync(app, $"{Page}/TestShop-web-1-20260502.log", await app.SignInWithAsync(_database, "LogFilesReader"));
        Assert.That(await entriesAsync(), Has.Length.EqualTo(3));
        _clock.Ahead = TimeSpan.FromMinutes(61);
        await jsonAsync(app, $"{Page}/TestShop-web-1-20260502.log", cookie);
        Assert.That(await entriesAsync(), Has.Length.EqualTo(4));
    }

    [TestCase("TestShop-web-1-20260501.log")]
    [TestCase("search?requestId=0HN1")]
    [TestCase("download?names=TestShop-web-1-20260501.log")]
    public async Task Without_its_entry_there_is_no_answer(string path)
    {
        _folder.Add("TestShop-web-1-20260501.log", "2026-05-01 12:00:00.000 INF [0HN1] secret\n");
        var (app, cookie) = await startAsync();
        await using var _ = app;
        await using var db = _database.Open();
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER Full BEFORE INSERT ON AuditEntries BEGIN SELECT RAISE(ABORT, 'full'); END");
        using var response = await app.SendAsync(HttpMethod.Get, $"{Page}/{path}", cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentDisposition, Is.Null);
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Something went wrong").And.Not.Contain("secret"));
    }

    [TestCase("TestShop-web-1-20260501.log")]
    [TestCase("search?requestId=0HN1")]
    [TestCase("download?names=TestShop-web-1-20260501.log")]
    public async Task A_page_of_another_site_leaves_no_entry(string path)
    {
        _folder.Add("TestShop-web-1-20260501.log", "one\n");
        var (app, cookie) = await startAsync();
        await using var _ = app;
        using var response = await app.SendAsync(HttpMethod.Get, $"{Page}/{path}", cookie, origin: null, site: "cross-site");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await entriesAsync(), Is.Empty);
    }

    [TestCase("?count=0")]
    [TestCase("?count=201")]
    [TestCase("?offset=-1")]
    [TestCase("?from=yesterday")]
    [TestCase("/TestShop-web-1-20260501.log?before=0")]
    [TestCase("/TestShop-web-1-20260501.log?before=-5")]
    [TestCase("/TestShop-web-1-20260501.log?before=x")]
    [TestCase("/search")]
    [TestCase("/search?requestId=")]
    [TestCase("/search?requestId=a%00b")]
    [TestCase("/search?requestId=0HN1&at=noon")]
    [TestCase("/download")]
    [TestCase("/download?names=TestShop-web-1-20260501.log&server=web-1")]
    public async Task Input_that_makes_no_sense_is_refused(string path)
    {
        _folder.Add("TestShop-web-1-20260501.log", "one\n");
        var (app, cookie) = await startAsync();
        await using var _ = app;
        Assert.That(await app.StatusOfAsync(Page + path, cookie), Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await app.StatusOfAsync($"{Page}/download?{string.Join('&', Enumerable.Range(0, 101).Select(i => $"names={i}"))}", cookie),
            Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await entriesAsync(), Is.Empty);
    }

    [Test]
    public async Task A_download_has_the_files_of_these_names()
    {
        const string Line = "2026-05-01 12:00:00.000 INF [1] caf\u00e9 \U0001F600\r\n";
        _folder.Add("TestShop-web-1-20260501.log", Line + "GET https://example.com/cb?token=abc123\n", noon);
        _folder.Add("TestShop-web-2-20260501.log", "no end", noon);
        _folder.Add("TestShop-web-3-20260501.log", "not asked for", noon);
        var (app, cookie) = await startAsync();
        await using var _ = app;
        using var response = await app.SendAsync(HttpMethod.Get,
            $"{Page}/download?names=TestShop-web-1-20260501.log&names=TestShop-web-2-20260501.log&names=TestShop-web-1-20260501.log", cookie);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/zip"));
        Assert.That($"{response.Content.Headers.ContentDisposition}", Does.Match(@"^attachment; filename=log-files-[0-9-]+\.zip$"));
        var files = await filesOfAsync(response);
        Assert.That(files, Is.EquivalentTo(new Dictionary<string, string>
        {
            ["TestShop-web-1-20260501.log"] = Line + "GET https://example.com/cb?token=***\n",
            ["TestShop-web-2-20260501.log"] = "no end"
        }));
        var entry = (await entriesAsync()).Single();
        Assert.That((entry.Kind, entry.Changes), Is.EqualTo(("LogFilesDownloaded", """[{"field":"Files","old":null,"new":2},""" +
            """{"field":"Names","old":null,"new":"TestShop-web-1-20260501.log, TestShop-web-2-20260501.log"}]""")));
    }

    [Test]
    public async Task A_download_has_all_files_of_a_time()
    {
        foreach (var day in Enumerable.Range(1, 9))
            _folder.Add($"TestShop-web-1-2026050{day}.log", $"2026-05-0{day} 09:00:00.000 INF [] text\n", noon.AddDays(day - 1));
        var (app, cookie) = await startAsync();
        await using var _ = app;
        using var response = await app.SendAsync(HttpMethod.Get, $"{Page}/download?server=web-1&from=2026-05-03T00:00:00Z&to=2026-05-06T00:00:00Z", cookie);
        Assert.That((await filesOfAsync(response)).Keys.Select(n => n[^5]), Is.EquivalentTo("345"));
        Assert.That((await entriesAsync()).Single().Changes, Is.EqualTo("""[{"field":"Server","old":null,"new":"web-1"},""" +
            """{"field":"From","old":null,"new":"2026-05-03T00:00:00.0000000Z"},{"field":"To","old":null,"new":"2026-05-06T00:00:00.0000000Z"},""" +
            """{"field":"Files","old":null,"new":3}]"""));
        Assert.That(await app.StatusOfAsync($"{Page}/download?server=web-9", cookie), Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task A_file_that_is_deleted_during_the_download_is_left_out()
    {
        // Larger than what waits between the server and the caller, so the second file is not open yet.
        var random = new byte[3_000_000];
        new Random(1).NextBytes(random);
        _folder.Add("TestShop-web-1-20260501.log", Convert.ToBase64String(random), noon);
        _folder.Add("TestShop-web-1-20260502.log", "gone", noon);
        _folder.Add("TestShop-web-1-20260503.log", "still there", noon);
        var (app, cookie) = await startAsync();
        await using var _ = app;
        using var response = await app.OpenAsync($"{Page}/download?{string.Join('&', new[] { 1, 2, 3 }.Select(d => $"names=TestShop-web-1-2026050{d}.log"))}", cookie);
        File.Delete(Path.Combine(_folder.Path, "TestShop-web-1-20260502.log"));
        Assert.That((await filesOfAsync(response)).Keys, Is.EquivalentTo(new[] { "TestShop-web-1-20260501.log", "TestShop-web-1-20260503.log" }));
    }

    [Test]
    public async Task A_part_of_an_archive_never_looks_like_all_of_it()
    {
        var good = _folder.Add("TestShop-web-1-20260501.log", "one\n");
        await using var app = await AdministrationTestApp.StartAsync(_database, use: a => a.MapGet("/test/download", (HttpContext context) =>
            // A folder cannot be read as a file.
            context.Response.WriteLogFilesAsync([new LogFile("a.log", "web-1", 4, noon, good), new LogFile("b.log", "web-1", 4, noon, _folder.Path)],
                DateTimeOffset.UtcNow, context.RequestAborted)));
        using var client = app.GetTestClient();
        Assert.That(async () => await client.GetByteArrayAsync("test/download"), Throws.Exception);
    }

    [Test]
    public async Task A_folder_that_is_gone_is_an_empty_list()
    {
        var (app, cookie) = await startAsync(folder: Path.Combine(_folder.Path, "missing"));
        await using var _ = app;
        Assert.That((int)(await jsonAsync(app, Page, cookie))["totalItemCount"]!, Is.Zero);
    }

    private static async Task<JsonNode> jsonAsync(WebApplication app, string path, string cookie)
    {
        using var response = await app.SendAsync(HttpMethod.Get, path, cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        return (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    }

    private static async Task<Dictionary<string, string>> filesOfAsync(HttpResponseMessage response)
    {
        using var content = new MemoryStream(await response.Content.ReadAsByteArrayAsync());
        await using var archive = new ZipArchive(content);
        var files = new Dictionary<string, string>();
        foreach (var entry in archive.Entries)
        {
            using var reader = new StreamReader(await entry.OpenAsync());
            files.Add(entry.FullName, await reader.ReadToEndAsync());
            Assert.That(entry.LastWriteTime.Date, Is.EqualTo(noon.Date).Or.GreaterThan(noon.Date), entry.LastWriteTime.ToString(CultureInfo.InvariantCulture));
        }
        return files;
    }

    private async Task<AuditEntry[]> entriesAsync()
    {
        await using var db = _database.Open();
        return await db.AuditEntries.Where(e => e.Kind.StartsWith("LogFile")).OrderBy(e => e.At).ToArrayAsync();
    }
}
