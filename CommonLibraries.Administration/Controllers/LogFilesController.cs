using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Authorization;
using CommonLibraries.Administration.Filters;
using CommonLibraries.Administration.Models.LogFiles.DTOs;
using CommonLibraries.Administration.Services.LogFiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Administration.Controllers;

/// <summary>The log files that this server can see. Reading them leaves an entry in the audit; the list does not.</summary>
[Route("api/administration/log-files")]
[Authorize(AdministrationPermissions.LogFilesReader)]
internal sealed class LogFilesController(ILogFileService logFiles, TimeProvider clock) : AdministrationController
{
    /// <summary>A page of the files, the one that was written last first.</summary>
    [HttpGet]
    public LogFilesDTO GetPage([FromQuery] LogFilePageDTO page) => logFiles.ReadPage(page);

    /// <summary>A part of a file: its end, or what is in front of a place in it.</summary>
    [HttpGet("{name}"), OwnPagesOnly]
    public Task<LogFilePartDTO> GetPart(string name, CancellationToken cancelToken, [Range(1, long.MaxValue)] long? before = null) =>
        logFiles.ReadPartAsync(name, before, cancelToken);

    /// <summary>What a request wrote into the log.</summary>
    [HttpGet("search"), OwnPagesOnly]
    public Task<LogSearchResultDTO> Search([FromQuery] LogSearchDTO search, CancellationToken cancelToken) =>
        logFiles.SearchAsync(search, cancelToken);

    /// <summary>Files in a ZIP file.</summary>
    [HttpGet("download"), OwnPagesOnly]
    public async Task Download([FromQuery] LogDownloadDTO download, CancellationToken cancelToken) =>
        await Response.WriteLogFilesAsync(await logFiles.StartDownloadAsync(download, cancelToken), clock.GetUtcNow(), cancelToken);
}
