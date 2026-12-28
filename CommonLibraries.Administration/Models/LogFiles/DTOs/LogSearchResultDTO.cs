namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>What a request wrote into the log.</summary>
internal sealed class LogSearchResultDTO
{
    /// <summary>The server that answered. It searched the files that it can see.</summary>
    public required string AnsweredBy { get; init; }

    /// <summary>The names of the files that were read, the newest first.</summary>
    public required IReadOnlyList<string> Files { get; init; }

    /// <summary>The entries, the oldest first.</summary>
    public required IReadOnlyList<LogEntryDTO> Entries { get; init; }

    /// <summary>True when there are more than 2,000 entries, or one is longer than 8,000 characters.</summary>
    public required bool Cut { get; init; }

    /// <summary>Set when the time was over before all files were read: what is older than this moment was not searched (UTC).</summary>
    public required DateTime? SearchedBackTo { get; init; }

    /// <summary>The server that answered the request, when none of its files is here.</summary>
    public required string? ServerNotHere { get; init; }
}
