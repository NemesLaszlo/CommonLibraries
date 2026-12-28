using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Administration.Models.Audit;

namespace CommonLibraries.Administration.Services.Audit;

/// <summary>Writes the changed fields into the column of an entry: <c>[{"field":"Price","old":1200,"new":1500}]</c>.</summary>
internal static class AuditChanges
{
    /// <summary>The most characters of the column. A list of an audit with larger entries would be slow to read.</summary>
    public const int MaxLength = 8000;

    /// <summary>The most characters of a value.</summary>
    public const int MaxValueLength = 500;

    // Letters such as é stay readable. No page puts this text into its HTML as it is.
    private static readonly JsonSerializerOptions options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The JSON, or null without a change. When it is too long, it has the names of the fields only.</summary>
    /// <exception cref="ArgumentException">A value is of a type that the audit does not know.</exception>
    public static string? ToJson(IEnumerable<AuditChange>? changes)
    {
        var all = changes?.ToArray() ?? [];
        if (all.Length == 0)
            return null;
        var json = write(all.Select(withValues));
        if (json.Length <= MaxLength)
            return json;
        var names = all.Select(c => new JsonObject { ["field"] = c.Field.Cut(AuditEntry.TargetLength), ["cut"] = true }).ToList();
        while ((json = write(names)).Length > MaxLength)
            names.RemoveRange(names.Count / 2, names.Count - names.Count / 2);
        return json;
    }

    /// <summary>
    /// The filter of an export, without the parts that are not used. The text of a search stays out, because it is often the name of a
    /// person.
    /// </summary>
    public static IEnumerable<AuditChange> OfFilter(string? search, params (string Field, object? Value)[] parts)
    {
        if (!string.IsNullOrWhiteSpace(search))
            yield return AuditChange.WithoutValues("Search");
        foreach (var (field, value) in parts)
        {
            var text = value is string[] texts ? string.Join(", ", texts) : value;
            if (text is not (null or ""))
                yield return new AuditChange(field, null, text);
        }
    }

    private static string write(IEnumerable<JsonObject> changes) =>
        new JsonArray([.. changes.Select(c => c.DeepClone())]).ToJsonString(options);

    private static JsonObject withValues(AuditChange change) => change.HasValues
        ? new JsonObject { ["field"] = change.Field, ["old"] = valueOf(change.Field, change.Old), ["new"] = valueOf(change.Field, change.New) }
        : new JsonObject { ["field"] = change.Field };

    private static JsonNode? valueOf(string field, object? value) => value switch
    {
        null => null,
        string text => cut(text),
        bool or byte or sbyte or short or ushort or int or uint or long or ulong or decimal => JsonSerializer.SerializeToNode(value),
        // JSON has no form for infinity.
        float or double => double.IsFinite(Convert.ToDouble(value, CultureInfo.InvariantCulture))
            ? JsonSerializer.SerializeToNode(value) : Convert.ToString(value, CultureInfo.InvariantCulture),
        char or Enum or Guid => value.ToString(),
        // Most databases do not tell the zone, and all times of an application should be UTC.
        DateTime time => (time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc))
            .ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset time => time.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("O", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("O", CultureInfo.InvariantCulture),
        TimeSpan time => time.ToString("c", CultureInfo.InvariantCulture),
        _ => throw new ArgumentException($"The audit cannot show the field {field}, because its value is a {value.GetType().Name}. Give it as a " +
            "text, or name its properties one by one.")
    };

    private static string cut(string text) => text.Length <= MaxValueLength ? text : $"{text.Cut(MaxValueLength - 1)}\u2026";
}
