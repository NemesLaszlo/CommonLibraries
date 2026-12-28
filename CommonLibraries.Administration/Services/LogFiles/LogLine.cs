namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>A line of a log file, or a part of a very long one.</summary>
/// <param name="Text">The text, without the line break.</param>
/// <param name="IsStart">True when the line starts here.</param>
/// <param name="IsEnd">True when a line break follows.</param>
internal readonly record struct LogLine(string Text, bool IsStart, bool IsEnd);
