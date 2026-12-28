using CommonLibraries.Administration.Models.LogFiles;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// Deletes the old log files of servers that are gone, such as containers from before an update. Serilog deletes only those of its own
/// server, when it begins a new one.
/// </summary>
internal sealed class LogFileCleaner(LogFileTarget target, LogFileCheck check, LogFileStore files, TimeProvider clock, ILogger<LogFileCleaner> log)
{
    // Another server can be in another time zone, and then its file of today has another day in its name.
    private static readonly TimeSpan shortest = TimeSpan.FromDays(2);

    /// <summary>Deletes the files, and the lock files of servers that have no other file left.</summary>
    /// <returns>How many log files are gone.</returns>
    public int Run()
    {
        if (check.Off != null)
            return 0;

        var problems = new List<Exception>();
        var deleted = target.KeepFor is { } keepFor ? deleteFiles(keepFor, problems) : 0;
        deleteLocks();

        if (problems.Count > 0)
            log.LogWarning(problems[0], "{Count} old log files of other servers could not be deleted from {Folder}. This is the reason for the first one",
                problems.Count, target.Folder);
        return deleted;
    }

    private int deleteFiles(TimeSpan keepFor, List<Exception> problems)
    {
        var end = clock.GetUtcNow().UtcDateTime - (keepFor > shortest ? keepFor : shortest);
        var today = clock.GetLocalNow().DateTime;

        var old = files.All().Where(file => file.Server != target.Server && file.Modified < end && !target.IsCurrent(file.Name, today));
        return old.Count(file => tryDelete(file, problems));
    }

    private static bool tryDelete(LogFile file, List<Exception> problems)
    {
        try
        {
            File.Delete(file.Path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problems.Add(ex);
            return false;
        }
    }

    /// <summary>A server that did not end normally leaves the file that kept its name.</summary>
    private void deleteLocks()
    {
        var servers = files.All().Select(file => file.Server).Append(target.Server).ToHashSet(StringComparer.Ordinal);
        var end = clock.GetUtcNow().UtcDateTime - shortest;
        foreach (var file in new DirectoryInfo(target.Folder!).EnumerateFiles("*.lock"))
        {
            var server = target.ServerOfLock(file.Name);
            if (server != null && !servers.Contains(server) && file.LastWriteTimeUtc < end)
                deleteUnlessTaken(file.FullName);
        }
    }

    private static void deleteUnlessTaken(string path)
    {
        try
        {
            // This opens only a file that no process has. It is deleted when it is closed.
            new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.DeleteOnClose
            }).Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Its server runs, or another node was faster. An empty file that stays does no harm.
        }
    }
}
