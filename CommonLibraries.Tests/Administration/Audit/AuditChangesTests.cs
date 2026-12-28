using System.Text.Json.Nodes;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.Audit;

namespace CommonLibraries.Tests.Administration.Audit;

/// <summary>The form of the changes in the database. Frontends read it.</summary>
public class AuditChangesTests
{
    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly object?[][] values =
    [
        [null, "null"],
        ["P\u00e9cs <b> \"x\"", "\"P\u00e9cs <b> \\\"x\\\"\""],
        ["two\nlines", "\"two\\nlines\""],
        [true, "true"],
        [-5, "-5"],
        [long.MaxValue, "9223372036854775807"],
        [12.50m, "12.50"],
        [1.5, "1.5"],
        [double.NaN, "\"NaN\""],
        [DayOfWeek.Friday, "\"Friday\""],
        [Guid.Empty, "\"00000000-0000-0000-0000-000000000000\""],
        [noon, "\"2026-05-01T12:00:00.0000000Z\""],
        [DateTime.SpecifyKind(noon, DateTimeKind.Unspecified), "\"2026-05-01T12:00:00.0000000Z\""],
        [noon.ToLocalTime(), "\"2026-05-01T12:00:00.0000000Z\""],
        [new DateTimeOffset(2026, 5, 1, 14, 0, 0, TimeSpan.FromHours(2)), "\"2026-05-01T12:00:00.0000000Z\""],
        [new DateOnly(2026, 5, 1), "\"2026-05-01\""],
        [new TimeOnly(12, 30), "\"12:30:00.0000000\""],
        [TimeSpan.FromDays(365), "\"365.00:00:00\""]
    ];

    [TestCaseSource(nameof(values))]
    public void Values_keep_their_type_where_JSON_has_one(object? value, string json) =>
        Assert.That(AuditChanges.ToJson([new AuditChange("A", value, null)]), Is.EqualTo($$"""[{"field":"A","old":{{json}},"new":null}]"""));

    [Test]
    public void Nothing_changed_is_null()
    {
        Assert.That(AuditChanges.ToJson(null), Is.Null);
        Assert.That(AuditChanges.ToJson([]), Is.Null);
    }

    [Test]
    public void A_long_text_is_cut_and_shows_it()
    {
        var changes = JsonNode.Parse(AuditChanges.ToJson([new AuditChange("A", new string('x', 500), new string('x', 501))])!)!;
        Assert.That((string)changes[0]!["old"]!, Is.EqualTo(new string('x', 500)));
        Assert.That((string)changes[0]!["new"]!, Is.EqualTo(new string('x', 499) + "\u2026"));
    }

    [Test]
    public void A_large_entry_keeps_the_names_of_the_fields()
    {
        var many = Enumerable.Range(0, 20).Select(i => new AuditChange($"Field{i}", new string('x', 500), i)).ToArray();
        var changes = JsonNode.Parse(AuditChanges.ToJson(many)!)!.AsArray();
        Assert.That(changes.Select(c => (string)c!["field"]!), Is.EqualTo(many.Select(c => c.Field)));
        Assert.That(changes.Select(c => c!.ToJsonString()), Is.All.Contains("\"cut\":true").And.All.Not.Contains("old"));
    }

    [Test]
    public void No_number_of_fields_passes_the_limit()
    {
        var json = AuditChanges.ToJson(Enumerable.Range(0, 5000).Select(i => new AuditChange($"Field{i}", i, null)))!;
        Assert.That(json, Has.Length.LessThanOrEqualTo(8000));
        Assert.That(JsonNode.Parse(json)!.AsArray(), Has.Count.GreaterThan(100));
    }
}
