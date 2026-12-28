namespace CommonLibraries.Administration.Models.LogFiles;

/// <summary>A log file that this server can see.</summary>
/// <param name="Name">Its name, without the folder.</param>
/// <param name="Server">The server that writes it, as it is in the name.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="Modified">When the last line was written (UTC).</param>
/// <param name="Path">Where it is. It never leaves the server.</param>
internal sealed record LogFile(string Name, string Server, long Size, DateTime Modified, string Path);
