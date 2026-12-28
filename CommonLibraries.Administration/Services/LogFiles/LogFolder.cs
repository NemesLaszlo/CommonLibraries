namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>The folder that the application gave, or null when this process writes no log files.</summary>
internal sealed record LogFolder(string? Path);
