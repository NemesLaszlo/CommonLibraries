using System.Text.Json.Serialization;

namespace CommonLibraries.Administration.Models.Status.DTOs;

/// <summary>A line of the status page.</summary>
internal sealed class StatusLineDTO
{
    /// <summary>What the line is about. The page has the words for it.</summary>
    public required string Name { get; init; }

    /// <summary>The job, health check or other thing that has this line, as a name to show. Null when there is only one.</summary>
    public string? Subject { get; init; }

    /// <summary>The value, in the form that <see cref="Type"/> says.</summary>
    public required string Value { get; init; }

    /// <summary>How to read the value.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<StatusValueType>))]
    public required StatusValueType Type { get; init; }

    /// <summary>Whether the value is good.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<StatusState>))]
    public required StatusState State { get; init; }
}
