using System.Text.Json;

namespace CommonLibraries.Administration.Models.Audit.DTOs;

/// <summary>An entry of the audit with everything that is known.</summary>
internal sealed class AuditEntryDTO : AuditItemDTO
{
    /// <summary>The server that wrote the entry.</summary>
    public string Server { get; set; } = "";

    /// <summary>The id of the request, to find its lines in the log. Null outside a request.</summary>
    public string? RequestId { get; set; }

    /// <summary>
    /// A list of <c>{ field, old, new }</c>, as it is stored. A field without <c>old</c> and <c>new</c> changed, but its values are not
    /// in the audit; with <c>cut</c>, all values together were too long.
    /// </summary>
    public JsonElement Changes { get; set; }
}
