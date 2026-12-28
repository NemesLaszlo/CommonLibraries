using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.AppConfig.LogLevels;
using CommonLibraries.Administration.Services.Status;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>Says on the status page which saved settings count on the node that answers, and the levels of its log.</summary>
internal sealed class AppConfigStatus(AppConfigLoader loader, IAppLogLevelService levels) : IStatusSource
{
    private const string Section = "AppConfig";

    public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken) => Task.FromResult<IReadOnlyList<StatusLine>>([.. lines()]);

    private IEnumerable<StatusLine> lines()
    {
        if (levels.CanChange)
            yield return StatusLine.Text(Section, "LogLevels", levels.Text);
        yield return StatusLine.YesNo(Section, "UseStored", loader.UseStored, loader.UseStored ? StatusState.Ok : StatusState.Warning);
        if (!loader.UseStored)
            yield break;
        yield return StatusLine.Number(Section, "Changed", loader.Current.Counting.Count);
        if (loader.Current.Ignored.Keys.Concat(loader.Current.Unknown).ToArray() is { Length: > 0 } ignored)
            yield return StatusLine.Text(Section, "Ignored", string.Join(", ", ignored), StatusState.Warning);
        if (loader.IsBehind)
            yield return StatusLine.YesNo(Section, "UpToDate", false, StatusState.Warning);
    }
}
