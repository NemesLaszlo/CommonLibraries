namespace CommonLibraries.Administration.Models.Status.DTOs;

/// <summary>Lines of the status page that belong together.</summary>
internal sealed class StatusSectionDTO
{
    /// <summary>The name of the group. The page has the words for it.</summary>
    public required string Name { get; init; }

    /// <summary>Its lines.</summary>
    public required IReadOnlyList<StatusLineDTO> Lines { get; init; }
}
