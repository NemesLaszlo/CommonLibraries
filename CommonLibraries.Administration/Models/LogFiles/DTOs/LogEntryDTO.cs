namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>An entry of a log file.</summary>
internal sealed class LogEntryDTO
{
    /// <summary>When it was written (UTC).</summary>
    public required DateTime At { get; init; }

    /// <summary>The level as it is in the file: <c>VRB</c>, <c>DBG</c>, <c>INF</c>, <c>WRN</c>, <c>ERR</c> or <c>FTL</c>.</summary>
    public required string Level { get; init; }

    /// <summary>The message, and in further lines the exception.</summary>
    public required string Text { get; init; }
}
