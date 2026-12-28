using CommonLibraries.Administration.Models.AppConfig.DTOs;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>Reads and saves the settings that administrators change.</summary>
internal interface IAppConfigService
{
    /// <summary>All settings, as the database has them now. So every server gives the same answer.</summary>
    Task<AppConfigDTO> ReadAsync(CancellationToken cancelToken);

    /// <summary>
    /// Saves new values and resets others, together with an entry of the audit. They count on this server at once and on the others after
    /// some seconds.
    /// </summary>
    /// <returns>The new state.</returns>
    /// <exception cref="AppException">A value is not allowed, or somebody else has saved since. Nothing is stored then.</exception>
    Task<AppConfigDTO> SaveAsync(SaveAppConfigDTO save, CancellationToken cancelToken);
}
