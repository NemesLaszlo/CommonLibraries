using CommonLibraries.Administration.Models.LogFiles;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// The log files in the folder of this server. A name from a request is only ever compared with the names in the folder, never made into
/// a path, so nothing outside of it can be opened.
/// </summary>
internal sealed class LogFileStore(LogFileWriter writer, LogFileName names)
{
    /// <summary>All files, the one that was written last first. Those of other servers are among them when the folder is shared.</summary>
    public IReadOnlyList<LogFile> All()
    {
        if (writer.Folder == null)
            return [];
        try
        {
            return
            [
                .. new DirectoryInfo(writer.Folder).EnumerateFiles().Select(read).OfType<LogFile>()
                    .OrderByDescending(f => f.Modified).ThenByDescending(f => f.Name, StringComparer.Ordinal)
            ];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }

    /// <summary>
    /// Opens a file while its server writes it, and does not keep that server from writing or deleting it. Null when the file is gone.
    /// </summary>
    public static FileStream? Open(LogFile file)
    {
        try
        {
            return isLink(new FileInfo(file.Path)) ? null : new FileStream(file.Path, new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.ReadWrite | FileShare.Delete,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan
            });
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private LogFile? read(FileInfo file)
    {
        if (names.ServerOf(file.Name) is not { } server || isLink(file))
            return null;
        try
        {
            // Windows lists a file that is being written with the size and the time of when it was opened.
            file.Refresh();
            return new LogFile(file.Name, server, file.Length, file.LastWriteTimeUtc, file.FullName);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    // The attribute alone is not enough: Windows also gives it to files that it stores without duplicates.
    private static bool isLink(FileInfo file) => file.Attributes.HasFlag(FileAttributes.ReparsePoint) && file.LinkTarget != null;
}
