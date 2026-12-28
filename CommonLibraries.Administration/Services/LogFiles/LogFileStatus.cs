using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.Status;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>Says on the status page whether this server writes log files, and how much there is.</summary>
internal sealed class LogFileStatus(LogFileTarget target, LogFileCheck check, LogFileStore store) : IStatusSource
{
    private const string Section = "LogFiles";

    public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken) => Task.FromResult<IReadOnlyList<StatusLine>>([.. lines()]);

    private IEnumerable<StatusLine> lines()
    {
        yield return StatusLine.YesNo(Section, "Enabled", check.Off == null, check.Off switch
        {
            null => StatusState.Ok,
            LogFilesOff.NotConfigured => StatusState.None,
            _ => StatusState.Warning
        });
        if (check.Off is { } reason)
            yield return StatusLine.Text(Section, "Reason", reason.ToString());
        if (check.IsNameTaken)
            yield return StatusLine.YesNo(Section, "OwnServerName", false, StatusState.Warning);
        if (target.Folder == null)
            yield break;

        if (!target.HasLineFormat)
            yield return StatusLine.YesNo(Section, "Searchable", false, StatusState.Warning);
        var files = store.All();
        yield return StatusLine.Number(Section, "Files", files.Count);
        yield return StatusLine.Number(Section, "Bytes", files.Sum(f => f.Size));
    }
}
