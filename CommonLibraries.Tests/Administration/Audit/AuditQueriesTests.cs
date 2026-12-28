using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace CommonLibraries.Tests.Administration.Audit;

/// <summary>List, search, filters and details on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite)]
[TestFixture(DatabaseEngine.Postgres, Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, Category = "Live")]
[TestFixture(DatabaseEngine.MySql, Category = "Live")]
public class AuditQueriesTests(DatabaseEngine engine)
{
    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private AdministrationDatabase _database = null!;
    private WebApplication _app = null!;
    private string _cookie = null!;
    private Account _ada = null!;
    private Account _agnes = null!;
    private Guid _gone;
    private Dictionary<string, AuditEntry> _entries = null!;

    // The tests only read, so all of them use the same rows.
    [OneTimeSetUp]
    public async Task Start()
    {
        EngineDatabase.NeedServer(engine);
        _database = new AdministrationDatabase(engine);
        _app = await AdministrationTestApp.StartAsync(_database);
        _cookie = await _app.SignInWithAsync(_database, "AuditReader");
        _ada = await _database.AddAccountAsync("Ada.Lovelace");
        _agnes = await _database.AddAccountAsync("\u00c1gnes_1");
        _gone = Guid.NewGuid();
        _entries = new()
        {
            ["disabled"] = entry(0, "AccountDisabled", _ada.Id, _agnes.Id),
            ["order"] = entry(1, "OrderPaid", target: "Order 10042", actorName: "Stripe"),
            ["sale"] = entry(2, "PriceChanged", _agnes.Id, target: "Sale 100%"),
            ["first"] = entry(3, "AccountDeleted", _gone, _gone),
            ["second"] = entry(3, "OrderPaid", _ada.Id, target: "Order_7"),
            ["last"] = entry(4, "OrderPaid", target: "Order 10043", changes: """[{"field":"Price","old":1200,"new":1500},{"field":"Email"}]""")
        };
        await _database.AddAsync([.. _entries.Values]);
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_app != null)
            await _app.DisposeAsync();
        if (_database != null)
            await _database.DisposeAsync();
    }

    [TestCase("lovelace", "second disabled", Description = "who did it")]
    [TestCase("ADA.", "second disabled")]
    [TestCase("gnes", "sale disabled", Description = "who did it, and whom it is about")]
    [TestCase("\u00c1gnes", "sale disabled", Description = "a capital letter that some databases cannot make small")]
    [TestCase("stripe", "order")]
    [TestCase("10042", "order")]
    [TestCase("ORDER 1004", "last order")]
    [TestCase("  order 1004  ", "last order")]
    [TestCase("%", "sale")]
    [TestCase("_", "second sale disabled")]
    [TestCase("ORDER_", "second")]
    [TestCase("' or 1=1 --", "")]
    [TestCase("nobody of this name", "")]
    [TestCase(" ", "last second first sale order disabled")]
    public async Task A_search_finds_a_part_of_the_names_and_of_the_target(string search, string expected)
    {
        await assertFindsAsync($"search={Uri.EscapeDataString(search)}", expected);
        Assert.That(await exportedAsync($"search={Uri.EscapeDataString(search)}"), Has.Length.EqualTo(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length));
    }

    [Test]
    public async Task Filters_can_be_combined()
    {
        await assertFindsAsync("kinds=OrderPaid", "last second order");
        await assertFindsAsync("kinds=PriceChanged&kinds=AccountDisabled", "sale disabled");
        await assertFindsAsync("kinds=", "last second first sale order disabled");
        await assertFindsAsync("kinds=NoSuchKind", "");
        await assertFindsAsync($"actorId={_ada.Id}", "second disabled");
        await assertFindsAsync($"accountId={_agnes.Id}", "disabled");
        await assertFindsAsync($"actorId={_gone}&accountId={_gone}", "first");
        await assertFindsAsync($"actorId={_ada.Id}&kinds=OrderPaid&search=order", "second");
    }

    [TestCase("2026-05-01T13:00:00Z", "2026-05-01T14:00:00Z", "order", Description = "the end does not count")]
    [TestCase("2026-05-01T15:00:00+02:00", "2026-05-01T17:00:00+02:00", "sale order")]
    [TestCase("2026-05-01T08:30:00-04:30", "2026-05-01T09:30:00-04:30", "order")]
    [TestCase("2026-05-01T13:00:00", "2026-05-01T14:00:00", "order", Description = "without an offset it is UTC")]
    [TestCase("2026-05-01T16:00:00Z", null, "last")]
    [TestCase(null, "2026-05-01T12:00:00.001Z", "disabled")]
    [TestCase("2026-05-02", null, "")]
    [TestCase("0001-01-01", "2026-05-02", "last second first sale order disabled")]
    public async Task Times_can_have_an_offset(string? from, string? to, string expected) =>
        await assertFindsAsync(string.Join('&', new[] { ("from", from), ("to", to) }.Where(t => t.Item2 != null)
            .Select(t => $"{t.Item1}={Uri.EscapeDataString(t.Item2!)}")), expected, limit: to == null);

    [Test]
    public async Task Pages_have_every_entry_once()
    {
        foreach (var asc in new[] { "", "&orderByAsc=true" })
        {
            var found = new List<string>();
            for (var offset = 0; offset < 8; offset += 2)
            {
                var page = await readAsync($"api/administration/audit?to=2026-06-01&count=2&offset={offset}{asc}");
                Assert.That((int)page["totalItemCount"]!, Is.EqualTo(6));
                Assert.That((int)page["count"]!, Is.EqualTo(2));
                found.AddRange(namesOf(page));
            }
            // The two in the middle have the same time.
            string[] expected = ["last", "", "", "sale", "order", "disabled"];
            Assert.That(found, Is.Unique.And.Count.EqualTo(6));
            Assert.That(found.Select(n => n is "first" or "second" ? "" : n), Is.EqualTo(asc == "" ? expected : expected.Reverse()));
        }
    }

    [Test]
    public async Task The_list_has_the_names_of_today_and_no_changes()
    {
        var page = await readAsync("api/administration/audit?to=2026-06-01");
        Assert.That((int)page["count"]!, Is.EqualTo(50));
        var items = page["items"]!.AsArray().ToDictionary(nameOf, i => i!.AsObject());
        Assert.That(items["disabled"].ToJsonString(), Is.EqualTo(new JsonObject
        {
            ["id"] = _entries["disabled"].Id,
            ["at"] = "2026-05-01T12:00:00Z",
            ["kind"] = "AccountDisabled",
            ["actorId"] = _ada.Id,
            ["actorName"] = "Ada.Lovelace",
            ["accountId"] = _agnes.Id,
            ["accountName"] = "\u00c1gnes_1",
            ["target"] = null
        }.ToJsonString()));
        Assert.That(((string?)items["order"]["actorName"], (Guid?)items["order"]["actorId"], (string?)items["order"]["target"]),
            Is.EqualTo(("Stripe", (Guid?)null, "Order 10042")));
        Assert.That(((string?)items["first"]["actorName"], (Guid?)items["first"]["actorId"], (string?)items["first"]["accountName"]),
            Is.EqualTo(((string?)null, (Guid?)_gone, (string?)null)), "an account that was deleted");
    }

    [Test]
    public async Task The_details_have_everything()
    {
        var entry = await readAsync($"api/administration/audit/{_entries["last"].Id}");
        Assert.That(entry["changes"]!.ToJsonString(), Is.EqualTo("""[{"field":"Price","old":1200,"new":1500},{"field":"Email"}]"""));
        Assert.That(((string?)entry["target"], (string?)entry["server"], (string?)entry["requestId"], (string?)entry["at"]),
            Is.EqualTo(("Order 10043", "web-1", "0HN1", "2026-05-01T16:00:00Z")));
        entry = await readAsync($"api/administration/audit/{_entries["disabled"].Id}");
        Assert.That(((string?)entry["actorName"], (string?)entry["accountName"], entry["changes"]!.ToJsonString()),
            Is.EqualTo(("Ada.Lovelace", "\u00c1gnes_1", "[]")));
    }

    private AuditEntry entry(int hours, string kind, Guid? actorId = null, Guid? accountId = null, string? target = null, string? actorName = null,
        string? changes = null) => new()
        {
            At = noon.AddHours(hours),
            Kind = kind,
            ActorId = actorId,
            AccountId = accountId,
            Target = target,
            ActorName = actorName,
            Changes = changes,
            Server = "web-1",
            RequestId = "0HN1"
        };

    /// <summary>The start of the application and the exports of other tests are in the audit too, but later.</summary>
    private async Task assertFindsAsync(string filter, string expected, bool limit = true)
    {
        var page = await readAsync($"api/administration/audit?{filter}{(limit ? "&to=2026-06-01" : "")}");
        // Those of the same time have no order that matters.
        Assert.That(namesOf(page), Is.EquivalentTo(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries)), filter);
        Assert.That((int)page["totalItemCount"]!, Is.EqualTo(namesOf(page).Length), filter);
    }

    private async Task<string[]> exportedAsync(string filter)
    {
        using var response = await _app.SendAsync(HttpMethod.Get, $"api/administration/audit/export?{filter}&to=2026-06-01", _cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return [.. (await response.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1)];
    }

    private async Task<JsonObject> readAsync(string path)
    {
        using var response = await _app.SendAsync(HttpMethod.Get, path, _cookie);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private string[] namesOf(JsonObject page) => [.. page["items"]!.AsArray().Select(nameOf)];

    private string nameOf(JsonNode? item) => _entries.Single(e => e.Value.Id == (Guid)item!["id"]!).Key;
}
