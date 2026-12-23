using System.Text.Json;
using System.Text.Json.Nodes;

namespace CommonLibraries;

/// <summary>Short forms of <see cref="JsonSerializer"/>.</summary>
public static class JsonExtensions
{
    private static readonly JsonSerializerOptions indentedOptions = new() { WriteIndented = true };

    /// <summary>Serializes the object by its runtime type.</summary>
    public static string ToJson(this object value, JsonSerializerOptions? options = null) => JsonSerializer.Serialize(value, options);

    /// <summary>Serializes the object by its runtime type, on several lines when <paramref name="indented"/> is true.</summary>
    public static string ToJson(this object value, bool indented) => value.ToJson(indented ? indentedOptions : null);

    /// <summary>Reads JSON into a <typeparamref name="T"/>.</summary>
    public static T? FromJson<T>(this string json, JsonSerializerOptions? options = null) => JsonSerializer.Deserialize<T>(json, options);

    /// <summary>Reads JSON into an object of <paramref name="type"/>.</summary>
    public static object? FromJson(this string json, Type type, JsonSerializerOptions? options = null) =>
        JsonSerializer.Deserialize(json, type, options);

    /// <summary>Turns the object into a JSON tree that can be changed.</summary>
    public static JsonNode? ToJsonObject(this object value) => JsonSerializer.SerializeToNode(value);
}
