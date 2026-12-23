using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.Services.AppSettingsPatch;

/// <summary>Reports what happened to <c>appsettings.json</c>: the update runs before there is a log.</summary>
public interface IAppSettingsPatchService
{
    /// <summary>Writes the messages of the update to the log.</summary>
    void LogEntries(ILogger log);
}
