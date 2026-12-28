using CommonLibraries.Administration.Models.AppConfig;

namespace CommonLibraries.Administration.Services.AppConfig.Logo;

/// <summary>Changes the logo for the app configuration page, and opens it for everybody.</summary>
internal interface ILogoService
{
    /// <summary>Saves a new logo with an entry of the audit. It counts on this node at once and on the others after some seconds.</summary>
    /// <param name="version">The version that the page shows.</param>
    /// <param name="file">The picture.</param>
    /// <param name="cancelToken">Ends the call.</param>
    /// <exception cref="AppException">
    /// The file is no picture or too large, or somebody else has saved since. The old logo stays then.
    /// </exception>
    Task SaveAsync(long version, Stream file, CancellationToken cancelToken);

    /// <summary>Removes the logo with an entry of the audit. Without a logo, nothing happens.</summary>
    /// <exception cref="AppException">Somebody else has saved since.</exception>
    Task RemoveAsync(long version, CancellationToken cancelToken);

    /// <summary>Opens the logo with this key. Null when it is not the one that counts, or when its file is gone.</summary>
    Task<ApplicationLogo?> OpenAsync(string key, CancellationToken cancelToken);

    /// <summary>
    /// Deletes a file that no row names any more. When that fails, the log has a line, and the caller goes on: the logo itself is right.
    /// </summary>
    Task DeleteFileAsync(string? key);
}
