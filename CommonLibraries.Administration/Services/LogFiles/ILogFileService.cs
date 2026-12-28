using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.LogFiles.DTOs;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>
/// Shows the log files that this server can see. Whoever reads one, searches or downloads leaves an entry in the audit, which is saved
/// before anything is answered: without the entry there is no answer.
/// </summary>
internal interface ILogFileService
{
    /// <summary>A page of the files, the one that was written last first.</summary>
    LogFilesDTO ReadPage(LogFilePageDTO page);

    /// <summary>A part of a file. All parts that somebody reads within an hour are one entry of the audit.</summary>
    /// <param name="name">The name of the file.</param>
    /// <param name="before">Where the part ends, or null for the end of the file.</param>
    /// <param name="cancelToken">Cancelled when the caller has left.</param>
    /// <exception cref="AppException">This server has no such file.</exception>
    Task<LogFilePartDTO> ReadPartAsync(string name, long? before, CancellationToken cancelToken);

    /// <summary>The entries of a request.</summary>
    Task<LogSearchResultDTO> SearchAsync(LogSearchDTO search, CancellationToken cancelToken);

    /// <summary>The files to download, after the entry of the audit is saved.</summary>
    /// <exception cref="AppException">This server has one of the files not, or none that fits the filter.</exception>
    Task<IReadOnlyList<LogFile>> StartDownloadAsync(LogDownloadDTO download, CancellationToken cancelToken);
}
