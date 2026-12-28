namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>A log file in the list.</summary>
internal sealed class LogFileDTO
{
    /// <summary>The name, to read or download it.</summary>
    public required string Name { get; init; }

    /// <summary>The server that writes it, as it is in the name.</summary>
    public required string Server { get; init; }

    /// <summary>The size in bytes.</summary>
    public long Size { get; init; }

    /// <summary>When the last line was written (UTC).</summary>
    public DateTime Modified { get; init; }
}
