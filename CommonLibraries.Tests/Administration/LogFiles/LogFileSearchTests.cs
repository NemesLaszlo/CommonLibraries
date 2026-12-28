using System.Net;
using System.Net.Http.Json;
using CommonLibraries.Administration.Models.ApiErrors;
using CommonLibraries.Administration.Models.LogFiles.DTOs;
using CommonLibraries.Administration.Services.LogFiles;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommonLibraries.Tests.Administration.LogFiles;

public class LogFileSearchTests
{
    private const string Search = "api/administration/log-files/search";
    private const string Id = "0HNB2V5QK3M7A:00000003";

    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private LogTestFolder _folder = null!;
    private AdministrationDatabase _database = null!;
    private WebApplication _app = null!;
    private string _cookie = null!;
    private SlowClock _clock = null!;

    [SetUp]
    public async Task Start()
    {
        _folder = new LogTestFolder();
        _database = new AdministrationDatabase();
        _clock = new SlowClock();
        _app = await _folder.StartAppAsync(_database, new() { ["Administration:LogFiles:Enabled"] = "false" }, "web-1",
            b => b.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_clock)));
        _cookie = await _app.SignInWithAsync(_database, "LogFilesReader");
    }

    [TearDown]
    public async Task Stop()
    {
        await _app.DisposeAsync();
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task All_entries_of_a_request_are_found_with_their_further_lines()
    {
        _folder.Add("TestShop-web-1-20260501.log",
            "2026-05-01 11:59:59.000 INF [] The log starts\n" +
            $"2026-05-01 12:00:00.000 INF [{Id}] POST /api/orders\n" +
            "2026-05-01 12:00:00.050 INF [0HNB2V5QK3M7A:00000004] Another request\n" +
            $"  that names {Id}\n" +
            $"2026-05-01 12:00:00.100 ERR [{Id}] It failed https://example.com/?token=abc123\n" +
            "  System.InvalidOperationException: No\n" +
            "     at Shop.Pay()\n" +
            $"2026-05-01 12:00:01.000 INF [] [{Id}] is only a text here\n", noon.AddSeconds(1));
        var found = await searchAsync($"requestId={Id}&at=2026-05-01T12:00:00Z");
        Assert.That(found.Entries.Select(e => (e.At, e.Level, e.Text)), Is.EqualTo(new[]
        {
            (noon, "INF", "POST /api/orders"),
            (noon.AddMilliseconds(100), "ERR", "It failed https://example.com/?token=***\nSystem.InvalidOperationException: No\n   at Shop.Pay()")
        }));
        Assert.That((found.AnsweredBy, found.Cut, found.SearchedBackTo, found.ServerNotHere), Is.EqualTo(("web-1", false, (DateTime?)null, (string?)null)));
        await using var db = _database.Open();
        Assert.That((await db.AuditEntries.SingleAsync(e => e.Kind == "LogFilesSearched")).Changes, Is.EqualTo(
            $$"""[{"field":"RequestId","old":null,"new":"{{Id}}"},{"field":"At","old":null,"new":"2026-05-01T12:00:00.0000000Z"}]"""));
    }

    [Test]
    public async Task With_a_time_only_two_of_many_files_are_read()
    {
        addDays(20);
        // At 00:02, when the request of the day before can have ended.
        var found = await searchAsync($"requestId={Id}&at=2026-05-11T00:02:00Z");
        Assert.That(found.Files, Is.EqualTo(["TestShop-web-1-20260511.log", "TestShop-web-1-20260510.log"]));
        Assert.That((await searchAsync($"requestId={Id}&at=2026-05-11T00:10:00Z")).Files,
            Is.EqualTo(["TestShop-web-1-20260512.log", "TestShop-web-1-20260511.log"]));
    }

    [Test]
    public async Task Without_a_time_that_of_the_api_error_counts()
    {
        addDays(20);
        _folder.Add("TestShop-web-2-20260511.log", $"2026-05-11 11:59:00.000 ERR [{Id}] Not on this server\n", noon.AddDays(10));
        await _database.AddAsync(new ApiError { At = noon.AddDays(10), Status = 500, Method = "GET", Path = "/", Server = "web-1", RequestId = Id });
        var found = await searchAsync($"requestId={Id}");
        Assert.That(found.Files, Is.EqualTo(["TestShop-web-1-20260512.log", "TestShop-web-1-20260511.log"]));
        Assert.That((found.Entries, found.ServerNotHere), Is.EqualTo((Array.Empty<LogEntryDTO>(), (string?)null)));
    }

    [Test]
    public async Task The_server_of_the_request_is_named_when_its_files_are_not_here()
    {
        addDays(3);
        await _database.AddAsync(new ApiError { At = noon, Status = 500, Method = "GET", Path = "/", Server = "web 2", RequestId = Id });
        var found = await searchAsync($"requestId={Id}");
        Assert.That((found.Files.Count, found.Entries.Count, found.AnsweredBy, found.ServerNotHere), Is.EqualTo((0, 0, "web-1", "web 2")));
    }

    [Test]
    public async Task Without_any_time_the_newest_files_come_first_and_one_more_after_the_first_find()
    {
        addDays(5);
        _folder.Add("TestShop-web-1-20260504.log", $"2026-05-04 00:00:00.100 INF [{Id}] End\n", noon.AddDays(3));
        _folder.Add("TestShop-web-1-20260503.log", $"2026-05-03 23:59:59.900 INF [{Id}] Start\n", noon.AddDays(2));
        _folder.Add("TestShop-web-2-20260503.log", "2026-05-03 23:59:59.900 INF [1] Of another server\n", noon.AddDays(2).AddHours(1));
        var found = await searchAsync($"requestId={Id}");
        Assert.That(found.Files, Is.EqualTo(["TestShop-web-1-20260505.log", "TestShop-web-1-20260504.log", "TestShop-web-1-20260503.log"]));
        Assert.That(found.Entries.Select(e => e.Text), Is.EqualTo(["Start", "End"]));
        Assert.That(found.SearchedBackTo, Is.Null);
    }

    [Test]
    public async Task A_search_ends_after_its_time_and_says_how_far_it_came()
    {
        addDays(20, lines: 10);
        // 45 lines until 20 seconds are over: four files, and a half.
        _clock.Step = TimeSpan.FromSeconds(20) / 44.5;
        var found = await searchAsync($"requestId={Id}");
        Assert.That(found.Files, Has.Count.EqualTo(5));
        Assert.That(found.SearchedBackTo, Is.EqualTo(new DateTime(2026, 5, 17, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Test]
    public async Task A_long_entry_is_cut()
    {
        _folder.Add("TestShop-web-1-20260501.log", $"2026-05-01 12:00:00.000 INF [{Id}] {new string('x', 500_000)}\n  more\n" +
            $"2026-05-01 12:00:00.100 INF [{Id}] Next\n", noon);
        var found = await searchAsync($"requestId={Id}&at=2026-05-01T12:00:00Z");
        Assert.That(found.Entries.Select(e => e.Text.Length), Is.EqualTo([LogFileSearch.MaxTextLength, 4]));
        Assert.That((found.Cut, found.SearchedBackTo), Is.EqualTo((true, (DateTime?)null)));
    }

    [TestCase(LogFileSearch.MaxEntries, false)]
    [TestCase(LogFileSearch.MaxEntries + 1, true)]
    public async Task Only_so_many_entries_are_answered(int entries, bool isCut)
    {
        _folder.Add("TestShop-web-1-20260501.log", string.Concat(Enumerable.Range(0, entries).Select(i => $"2026-05-01 12:00:00.000 INF [{Id}] {i}\n")), noon);
        var found = await searchAsync($"requestId={Id}&at=2026-05-01T12:00:00Z");
        Assert.That((found.Entries.Count, found.Cut), Is.EqualTo((LogFileSearch.MaxEntries, isCut)));
        Assert.That(found.Entries[^1].Text, Is.EqualTo($"{LogFileSearch.MaxEntries - 1}"));
    }

    [Test]
    public async Task The_runs_of_a_job_are_found_by_its_name()
    {
        _folder.Add("TestShop-web-1-20260501.log", "2026-05-01 12:00:00.000 INF [HostedJob 'CleanUp'] Done\n", noon);
        Assert.That((await searchAsync("requestId=HostedJob%20'CleanUp'")).Entries.Single().Text, Is.EqualTo("Done"));
    }

    [Test]
    public async Task What_the_application_writes_is_what_the_search_finds()
    {
        await using var app = await _folder.StartAppAsync(_database, server: "web-1");
        using var missing = await app.SendAsync(HttpMethod.Get, "api/administration/log-files/none", _cookie);
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var id = (string)(await missing.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonNode>())!["requestId"]!;
        using var response = await app.SendAsync(HttpMethod.Get, $"{Search}?requestId={id}", _cookie);
        var found = (await response.Content.ReadFromJsonAsync<LogSearchResultDTO>())!;
        Assert.That(found.Entries.Select(e => (e.Level, e.Text.Contains("This server has no such log file", StringComparison.Ordinal))), Has.Some.EqualTo(("WRN", true)));
    }

    /// <summary>A file for each of the first days of May, last written at the midnight that ends the day.</summary>
    private void addDays(int days, int lines = 1)
    {
        for (var day = 1; day <= days; day++)
            _folder.Add($"TestShop-web-1-202605{day:00}.log",
                string.Concat(Enumerable.Range(0, lines).Select(i => $"2026-05-{day:00} 09:00:{i:00}.000 INF [1] text\n")), noon.AddHours(-12).AddDays(day));
    }

    private async Task<LogSearchResultDTO> searchAsync(string query)
    {
        using var response = await _app.SendAsync(HttpMethod.Get, $"{Search}?{query}", _cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await response.Content.ReadFromJsonAsync<LogSearchResultDTO>())!;
    }

    /// <summary>A clock on which every look takes some time.</summary>
    private sealed class SlowClock : TimeProvider
    {
        private long _looks;

        public TimeSpan Step { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Step.Ticks * Interlocked.Increment(ref _looks);
    }
}
