namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>A page of the log files that a server can see.</summary>
internal sealed class LogFilesDTO : PaginationDTO<LogFileDTO>
{
    /// <summary>The server that answered. Without a shared folder, others have files that are not here.</summary>
    public required string AnsweredBy { get; init; }

    /// <summary>True when this server writes log files.</summary>
    public required bool Enabled { get; init; }

    /// <summary>
    /// Why it writes none: <c>NoFolder</c>, <c>SwitchedOff</c>, <c>NoStandardLogging</c> or <c>CannotWrite</c>. Null when it does.
    /// </summary>
    public string? Reason { get; init; }
}
