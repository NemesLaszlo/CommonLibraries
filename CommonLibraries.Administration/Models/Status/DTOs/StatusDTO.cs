namespace CommonLibraries.Administration.Models.Status.DTOs;

/// <summary>The status page.</summary>
internal sealed class StatusDTO
{
    /// <summary>The name of the server that answered.</summary>
    public required string Server { get; init; }

    /// <summary>When it answered (UTC).</summary>
    public required DateTime At { get; init; }

    /// <summary>The groups of lines, those of the library first.</summary>
    public required IReadOnlyList<StatusSectionDTO> Sections { get; init; }
}
