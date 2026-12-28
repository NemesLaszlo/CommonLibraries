using CommonLibraries.Administration.Models.LogFiles;
using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.Status;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.LogFiles;

/// <summary>Says on the status page whether this server writes log files, and how much there is.</summary>
internal sealed class LogFileStatus(LogFileWriter writer, LogFileStore store, IOptions<LogFileSettings> settings) : IStatusSource
{
    private const string Section = "LogFiles";

    public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken) => Task.FromResult<IReadOnlyList<StatusLine>>([.. lines()]);

    private IEnumerable<StatusLine> lines()
    {
        yield return StatusLine.YesNo(Section, "Enabled", writer.Off == null, writer.Off switch
        {
            null => StatusState.Ok,
            LogFilesOff.NoFolder or LogFilesOff.SwitchedOff => StatusState.None,
            _ => StatusState.Warning
        });
        if (writer.Off is { } reason)
            yield return StatusLine.Text(Section, "Reason", reason.ToString());
        if (writer.HasNoTurns)
            yield return StatusLine.YesNo(Section, "TakesTurns", false, StatusState.Warning);
        if (writer.Folder == null)
            yield break;
        yield return StatusLine.Duration(Section, "KeepFor", settings.Value.KeepFor);
        var files = store.All();
        yield return StatusLine.Number(Section, "Files", files.Count);
        yield return StatusLine.Number(Section, "Bytes", files.Sum(f => f.Size));
        var lost = writer.LostInLastHour();
        yield return StatusLine.Number(Section, "NotWrittenInLastHour", lost, lost == 0 ? StatusState.Ok : StatusState.Warning);
    }
}
