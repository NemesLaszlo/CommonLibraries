namespace CommonLibraries.Administration.Models.LogFiles.DTOs;

/// <summary>A part of a log file.</summary>
internal sealed class LogFilePartDTO
{
    /// <summary>The name of the file.</summary>
    public required string Name { get; init; }

    /// <summary>The size of the file in bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Where the part starts, in bytes. Ask for the part before this place to read on; 0 is the start of the file.</summary>
    public required long Start { get; init; }

    /// <summary>Where the part ends, in bytes.</summary>
    public required long End { get; init; }

    /// <summary>The lines.</summary>
    public required string Text { get; init; }

    /// <summary>True when the part starts within a line, because the line is longer than a part.</summary>
    public required bool Cut { get; init; }
}
