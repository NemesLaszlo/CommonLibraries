namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>The first line of an entry in a log file.</summary>
internal readonly record struct LogLineHead(DateTime At, string Level, string RequestId, string Text);
